using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Suppliers;
using Elmahata.Domain.Suppliers;
using Elmahata.Infrastructure;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class SupplierTests : DatabaseTest
{
    private static readonly byte[] ValidPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01];
    private static readonly byte[] ValidJpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];

    public SupplierTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Company_supplier_crud_enforces_unique_name_and_in_use_delete_guard()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedOwnerAsync(cancellationToken);

        await using var scope = CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<SupplierService>();
        var reader = scope.ServiceProvider.GetRequiredService<SupplierReader>();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var created = await service.CreateAsync(
            new CreateSupplierRequest
            {
                Kind = SupplierKind.Company,
                Name = "شركة النور للتوزيع",
                Phone = "01012345678",
                Address = "المنصورة",
            },
            cancellationToken);
        created.IsSuccess.ShouldBeTrue();
        created.Value.NationalIdMasked.ShouldBeNull();

        var duplicate = await service.CreateAsync(
            new CreateSupplierRequest { Kind = SupplierKind.Company, Name = "شركة النور للتوزيع" },
            cancellationToken);
        duplicate.IsFailure.ShouldBeTrue();
        duplicate.Error.Code.ShouldBe(ErrorCodes.SupplierNameTaken);

        var updated = await service.UpdateAsync(
            created.Value.Id,
            new UpdateSupplierRequest
            {
                Name = "شركة النور الحديثة",
                Phone = "01099998888",
                IsActive = true,
            },
            cancellationToken);
        updated.IsSuccess.ShouldBeTrue();
        updated.Value.Name.ShouldBe("شركة النور الحديثة");

        var list = await reader.ListAsync(new SupplierListQuery { Search = "النور" }, cancellationToken);
        list.TotalCount.ShouldBe(1);

        // Identity endpoints reject company suppliers.
        var companyIdentity = await reader.GetIdentityAsync(created.Value.Id, cancellationToken);
        companyIdentity.IsFailure.ShouldBeTrue();
        companyIdentity.Error.Code.ShouldBe(ErrorCodes.SupplierNotIndividual);

        // Unused supplier can be soft-deleted.
        var deleted = await service.DeleteAsync(created.Value.Id, cancellationToken);
        deleted.IsSuccess.ShouldBeTrue();

        var afterDelete = await reader.GetAsync(created.Value.Id, cancellationToken);
        afterDelete.IsFailure.ShouldBeTrue();

        // Create a second supplier with a non-zero balance and verify delete is blocked.
        var used = await service.CreateAsync(
            new CreateSupplierRequest { Kind = SupplierKind.Company, Name = "شركة الميزان" },
            cancellationToken);
        used.IsSuccess.ShouldBeTrue();

        var branchId = await context.Branches.Select(b => b.Id).FirstAsync(cancellationToken);
        context.SupplierBranchBalances.Add(new SupplierBranchBalance
        {
            SupplierId = used.Value.Id,
            BranchId = branchId,
            Balance = 500m,
            UpdatedAtUtc = Factory.Clock.UtcNow,
        });
        await context.SaveChangesAsync(cancellationToken);

        var deleteUsed = await service.DeleteAsync(used.Value.Id, cancellationToken);
        deleteUsed.IsFailure.ShouldBeTrue();
        deleteUsed.Error.Code.ShouldBe(ErrorCodes.SupplierInUse);
    }

    [Fact]
    public async Task Individual_seller_encrypts_national_id_and_images_and_audits_identity_views()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedOwnerAsync(cancellationToken);

        await using var scope = CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<SupplierService>();
        var reader = scope.ServiceProvider.GetRequiredService<SupplierReader>();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Missing phone is rejected.
        var noPhone = await service.CreateAsync(
            new CreateSupplierRequest
            {
                Kind = SupplierKind.Individual,
                Name = "أحمد محمود",
                NationalId = "29505121234567",
            },
            cancellationToken);
        noPhone.IsFailure.ShouldBeTrue();
        noPhone.Error.Code.ShouldBe(ErrorCodes.SupplierPhoneRequired);

        // Invalid national ID is rejected.
        var badId = await service.CreateAsync(
            new CreateSupplierRequest
            {
                Kind = SupplierKind.Individual,
                Name = "أحمد محمود",
                Phone = "01111111111",
                NationalId = "12345",
            },
            cancellationToken);
        badId.IsFailure.ShouldBeTrue();
        badId.Error.Code.ShouldBe(ErrorCodes.SupplierNationalIdInvalid);

        // Valid individual seller creation.
        const string plainNationalId = "29505121234567";
        var created = await service.CreateAsync(
            new CreateSupplierRequest
            {
                Kind = SupplierKind.Individual,
                Name = "أحمد محمود",
                Phone = "01111111111",
                NationalId = plainNationalId,
            },
            cancellationToken);
        created.IsSuccess.ShouldBeTrue();
        created.Value.NationalIdMasked.ShouldBe("**********4567");

        // Duplicate national ID is rejected.
        var dupId = await service.CreateAsync(
            new CreateSupplierRequest
            {
                Kind = SupplierKind.Individual,
                Name = "شخص آخر",
                Phone = "01222222222",
                NationalId = plainNationalId,
            },
            cancellationToken);
        dupId.IsFailure.ShouldBeTrue();
        dupId.Error.Code.ShouldBe(ErrorCodes.SupplierNationalIdTaken);

        // Stored DB value is encrypted, never plaintext.
        var storedIdentity = await context.SupplierIdentities
            .AsNoTracking()
            .SingleAsync(x => x.SupplierId == created.Value.Id, cancellationToken);
        storedIdentity.NationalIdEncrypted.ShouldNotBe(plainNationalId);
        storedIdentity.NationalIdLast4.ShouldBe("4567");

        // Owner identity read returns decrypted national ID and logs audit entry.
        var identityResult = await reader.GetIdentityAsync(created.Value.Id, cancellationToken);
        identityResult.IsSuccess.ShouldBeTrue();
        identityResult.Value.NationalId.ShouldBe(plainNationalId);

        // Reject invalid image bytes.
        var invalidImage = await service.SetIdentityImageAsync(
            created.Value.Id,
            IdentityImageSide.Front,
            [1, 2, 3, 4],
            cancellationToken);
        invalidImage.IsFailure.ShouldBeTrue();
        invalidImage.Error.Code.ShouldBe(ErrorCodes.SupplierIdentityImageInvalid);

        // Upload and retrieve encrypted front and back images.
        (await service.SetIdentityImageAsync(created.Value.Id, IdentityImageSide.Front, ValidPng, cancellationToken))
            .IsSuccess.ShouldBeTrue();
        (await service.SetIdentityImageAsync(created.Value.Id, IdentityImageSide.Back, ValidJpeg, cancellationToken))
            .IsSuccess.ShouldBeTrue();

        var frontImage = await reader.GetIdentityImageAsync(created.Value.Id, IdentityImageSide.Front, cancellationToken);
        frontImage.IsSuccess.ShouldBeTrue();
        frontImage.Value.ContentType.ShouldBe("image/png");
        frontImage.Value.Content.ShouldBe(ValidPng);

        var backImage = await reader.GetIdentityImageAsync(created.Value.Id, IdentityImageSide.Back, cancellationToken);
        backImage.IsSuccess.ShouldBeTrue();
        backImage.Value.ContentType.ShouldBe("image/jpeg");
        backImage.Value.Content.ShouldBe(ValidJpeg);

        // Remove front image and confirm 404 afterwards.
        (await service.RemoveIdentityImageAsync(created.Value.Id, IdentityImageSide.Front, cancellationToken))
            .IsSuccess.ShouldBeTrue();
        (await reader.GetIdentityImageAsync(created.Value.Id, IdentityImageSide.Front, cancellationToken))
            .IsFailure.ShouldBeTrue();

        // Confirm identity views were audited.
        var viewCount = await context.ActivityLogs
            .IgnoreQueryFilters()
            .CountAsync(
                log => log.EntityType == ActivityEntityTypes.Supplier
                    && log.Action == ActivityActions.SupplierIdentityViewed,
                cancellationToken);
        viewCount.ShouldBe(3);
    }

    private async Task SeedOwnerAsync(CancellationToken cancellationToken)
    {
        await Factory.Services.InitializeDatabaseAsync(applyMigrations: false, requireOwner: true, cancellationToken);
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = await context.Users.SingleAsync(cancellationToken);
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.UserId = owner.Id;
        Factory.CurrentUser.BranchId = null;
        Factory.CurrentUser.HasAllBranchAccess = true;
    }
}