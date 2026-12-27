using Elmahata.Application.Abstractions;
using Elmahata.Application.Authentication;
using Elmahata.Application.Common;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class CustomerAccounts(IAppDbContext db, IClock clock, IPasswordHasher passwords,
    UnknownUserPasswordHash unknown, IRefreshTokenGenerator tokens, CustomerSessions sessions,
    ICustomerProofDelivery proof, ICustomerGoogleVerifier google, ISaveConflictDetector conflicts, ICustomerAccountLock accountLock)
{
    private static readonly Error Invalid = Error.Unauthorized("بيانات دخول العميل غير صالحة.", "web_customer_credentials_invalid");
    private static readonly Error Unavailable = Error.Conflict("تعذر إكمال التسجيل. استخدم الدخول أو استعادة الحساب إن كان لديك حساب.",
        "web_customer_registration_unavailable");
    private static readonly Error InvalidProof = Error.Validation("رمز التحقق غير صالح أو منتهي.", "web_customer_proof_invalid");

    public async Task<Result> BeginSignupAsync(CustomerSignupRequest request, CancellationToken token)
    {
        if (!EgyptianPhone.TryNormalize(request.Phone, out var phone))
        {
            return Result.Failure(Error.Validation("رقم الهاتف غير صالح.", "customer_phone_invalid"));
        }

        var email = Email(request.Email);
        var now = clock.UtcNow;
        await using (var transaction = await db.BeginConsistentReadAsync(token))
        {
            var latestExpiry = now.AddMinutes(19);
            if (await db.CustomerSignups.AnyAsync(row =>
                (row.Email == email || row.Phone == phone) && row.ExpiresAtUtc > latestExpiry, token))
            {
                return Result.Success();
            }

            var emailProof = tokens.Create();
            var phoneProof = tokens.Create();
            db.CustomerSignups.Add(new()
            {
                Email = email, Phone = phone, EmailProofHash = tokens.Hash(emailProof),
                PhoneProofHash = tokens.Hash(phoneProof), ExpiresAtUtc = now.AddMinutes(20),
            });
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            await proof.SendEmailAsync(email, "signup", emailProof, token);
            await proof.SendPhoneAsync(phone, phoneProof, token);
        }

        return Result.Success();
    }

    public async Task<Result<CustomerSession>> RegisterAsync(CustomerRegistration request, CancellationToken token)
    {
        var email = Email(request.Email);
        var name = request.FullName.Trim();
        var searchName = SearchNormalizer.Normalize(name);
        if (searchName.Length == 0 || (request.Password is null) == (request.GoogleToken is null))
        {
            return Result<CustomerSession>.Failure(Error.Validation("أدخل الاسم ووسيلة دخول واحدة."));
        }

        if (request.Password is not null && PasswordPolicy.Check(request.Password, email).Count > 0)
        {
            return WeakPassword();
        }

        var identity = request.GoogleToken is null ? null : await google.VerifyAsync(request.GoogleToken, token);
        if (request.GoogleToken is not null && (identity is null || Email(identity.Email) != email))
        {
            return Result<CustomerSession>.Failure(Invalid);
        }

        var emailHash = tokens.Hash(request.EmailProof);
        var phoneHash = tokens.Hash(request.PhoneProof);
        var now = clock.UtcNow;
        var passwordHash = request.Password is null ? null : passwords.Hash(request.Password);
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var signup = await db.CustomerSignups.SingleOrDefaultAsync(row => row.Email == email &&
            row.EmailProofHash == emailHash && row.PhoneProofHash == phoneHash &&
            row.UsedAtUtc == null && row.ExpiresAtUtc > now, token);
        if (signup is null)
        {
            return Result<CustomerSession>.Failure(InvalidProof);
        }

        var customer = await db.Customers.SingleOrDefaultAsync(row => row.NormalizedPhone == signup.Phone, token);
        var existingCustomerId = customer?.Id;
        var googleSubject = identity?.Subject;
        if (customer is { IsActive: false } || await db.CustomerAccounts.IgnoreQueryFilters().AnyAsync(row =>
            row.Email == email || (existingCustomerId != null && row.CustomerId == existingCustomerId) ||
            (googleSubject != null && row.GoogleSubject == googleSubject), token))
        {
            return Result<CustomerSession>.Failure(Unavailable);
        }

        try
        {
            if (customer is null)
            {
                customer = new Customer { FullName = name, SearchName = searchName, Phone = signup.Phone, NormalizedPhone = signup.Phone };
                db.Customers.Add(customer);
                await db.SaveChangesAsync(token);
            }

            var account = new CustomerAccount
            {
                CustomerId = customer.Id, Email = email, PasswordHash = passwordHash, GoogleSubject = identity?.Subject,
            };
            db.CustomerAccounts.Add(account);
            signup.UsedAtUtc = now;
            sessions.Issue(account, out var session);
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return Result<CustomerSession>.Success(session);
        }
        catch (DbUpdateException exception) when (conflicts.Detect(exception) == SaveConflict.DuplicateValue)
        {
            return Result<CustomerSession>.Failure(Unavailable);
        }
    }

    public async Task<Result<CustomerSession>> LoginAsync(CustomerLogin request, CancellationToken token)
    {
        var email = Email(request.Email);
        var accountId = await ActiveAccounts().AsNoTracking().Where(row => row.Email == email)
            .Select(row => (int?)row.Id).SingleOrDefaultAsync(token);
        if (accountId is not int id)
        {
            unknown.Verify(request.Password);
            return Result<CustomerSession>.Failure(Invalid);
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        await accountLock.AcquireAsync(id, token);
        var account = await ActiveAccounts().SingleOrDefaultAsync(row => row.Id == id && row.Email == email, token);
        var valid = account?.PasswordHash is { } hash
            ? passwords.Verify(request.Password, hash)
            : unknown.Verify(request.Password);
        var now = clock.UtcNow;
        if (account is null || account.IsLockedOut(now))
        {
            return Result<CustomerSession>.Failure(Invalid);
        }

        if (!valid)
        {
            if (account.PasswordHash is not null)
            {
                account.RegisterFailedLogin(now);
                await db.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
            }

            return Result<CustomerSession>.Failure(Invalid);
        }

        account.RegisterSuccessfulLogin(now);
        var session = await SaveSessionAsync(account, token);
        await transaction.CommitAsync(token);
        return session;
    }

    public async Task<Result<CustomerSession>> GoogleAsync(string credential, CancellationToken token)
    {
        var identity = await google.VerifyAsync(credential, token);
        if (identity is null)
        {
            return Result<CustomerSession>.Failure(Invalid);
        }

        var accountId = await ActiveAccounts().AsNoTracking().Where(row => row.GoogleSubject == identity.Subject)
            .Select(row => (int?)row.Id).SingleOrDefaultAsync(token);
        if (accountId is not int id)
        {
            return Result<CustomerSession>.Failure(Invalid);
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        await accountLock.AcquireAsync(id, token);
        var account = await ActiveAccounts().SingleOrDefaultAsync(row => row.Id == id && row.GoogleSubject == identity.Subject, token);
        if (account is null)
        {
            return Result<CustomerSession>.Failure(Invalid);
        }

        var session = await SaveSessionAsync(account, token);
        await transaction.CommitAsync(token);
        return session;
    }

    public async Task<Result> LinkGoogleAsync(int accountId, string credential, CancellationToken token)
    {
        var identity = await google.VerifyAsync(credential, token);
        if (identity is null)
        {
            return Result.Failure(Invalid);
        }

        var email = Email(identity.Email);
        await using var transaction = await db.BeginConsistentReadAsync(token);
        await accountLock.AcquireAsync(accountId, token);
        var account = await ActiveAccounts().SingleOrDefaultAsync(row => row.Id == accountId && row.Email == email, token);
        if (account is null || (account.GoogleSubject != null && account.GoogleSubject != identity.Subject) ||
            await db.CustomerAccounts.IgnoreQueryFilters().AnyAsync(row => row.Id != accountId && row.GoogleSubject == identity.Subject, token))
        {
            return Result.Failure(Invalid);
        }

        account.GoogleSubject = identity.Subject;
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return Result.Success();
    }

    public async Task ForgotAsync(string address, CancellationToken token)
    {
        var email = Email(address);
        var accountId = await ActiveAccounts().AsNoTracking().Where(row => row.Email == email)
            .Select(row => (int?)row.Id).SingleOrDefaultAsync(token);
        if (accountId is not int id)
        {
            return;
        }

        string secret;
        await using (var transaction = await db.BeginConsistentReadAsync(token))
        {
            await accountLock.AcquireAsync(id, token);
            var now = clock.UtcNow;
            var account = await ActiveAccounts().SingleOrDefaultAsync(row => row.Id == id && row.Email == email, token);
            if (account is null || await db.CustomerPasswordResets.AnyAsync(row =>
                row.CustomerAccountId == account.Id && row.CreatedAtUtc > now.AddMinutes(-1), token))
            {
                return;
            }

            secret = tokens.Create();
            db.CustomerPasswordResets.Add(new()
            {
                CustomerAccountId = account.Id, TokenHash = tokens.Hash(secret),
                CreatedAtUtc = now, ExpiresAtUtc = now.AddMinutes(20),
            });
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
        }

        await proof.SendEmailAsync(email, "reset-password", secret, token);
    }

    public async Task<Result> ResetAsync(CustomerResetPassword request, CancellationToken token)
    {
        var hash = tokens.Hash(request.Token);
        // Discover the owner without keeping a reset-row read lock, then re-read after the account lock.
        var accountId = await db.CustomerPasswordResets.AsNoTracking().Where(row => row.TokenHash == hash)
            .Select(row => (int?)row.CustomerAccountId).SingleOrDefaultAsync(token);
        if (accountId is not int id)
        {
            return Result.Failure(InvalidProof);
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        await accountLock.AcquireAsync(id, token);
        var now = clock.UtcNow;
        var reset = await db.CustomerPasswordResets.SingleOrDefaultAsync(row =>
            row.CustomerAccountId == id && row.TokenHash == hash && row.UsedAtUtc == null && row.ExpiresAtUtc > now, token);
        if (reset is null)
        {
            return Result.Failure(InvalidProof);
        }

        var account = await ActiveAccounts().SingleOrDefaultAsync(row => row.Id == reset.CustomerAccountId, token);
        if (account is null)
        {
            return Result.Failure(InvalidProof);
        }

        if (PasswordPolicy.Check(request.Password, account.Email).Count > 0)
        {
            return Result.Failure(WeakPassword().Error!);
        }

        account.PasswordHash = passwords.Hash(request.Password);
        account.Unlock();
        var outstanding = await db.CustomerPasswordResets.Where(row => row.CustomerAccountId == account.Id &&
            row.UsedAtUtc == null && row.ExpiresAtUtc > now).ToListAsync(token);
        foreach (var item in outstanding)
        {
            item.UsedAtUtc = now;
        }
        await sessions.RevokeAllAsync(account.Id, token);
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return Result.Success();
    }

    private IQueryable<CustomerAccount> ActiveAccounts() => db.CustomerAccounts.Where(row => row.IsActive &&
        db.Customers.Any(customer => customer.Id == row.CustomerId && customer.IsActive));

    private async Task<Result<CustomerSession>> SaveSessionAsync(CustomerAccount account, CancellationToken token)
    {
        sessions.Issue(account, out var session);
        await db.SaveChangesAsync(token);
        return Result<CustomerSession>.Success(session);
    }

    private static Result<CustomerSession> WeakPassword() => Result<CustomerSession>.Failure(
        Error.Validation("كلمة المرور لا تستوفي شروط الأمان.", "web_customer_password_invalid"));

    private static string Email(string value) => value.Trim().ToLowerInvariant();
}
