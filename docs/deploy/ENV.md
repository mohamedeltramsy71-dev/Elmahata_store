# متغيرات البيئة في الإنتاج

كل إعداد يُقرأ من الـ Configuration، وفي الإنتاج يُمرَّر كمتغير بيئة. الصيغة: كل `:` في اسم الإعداد تصبح `__` (شرطتان سفليتان).
مثال: ‏`Jwt:SigningKey` ← `Jwt__SigningKey`، وعناصر القوائم بأرقام: `Cors__AllowedOrigins__0`.

قواعد لا تتغير:

- لا قيمة سرية داخل الكود ولا داخل أي ملف في المستودع، ولا في `appsettings*.json`.
- محلياً تُحفظ الأسرار بـ `dotnet user-secrets`، وفي الإنتاج بمتغيرات البيئة (أو مخزن أسرار الاستضافة).
- لا يُسجَّل أي سر في السجلات، ولا يُرسَل في Query String.
- حساب قاعدة البيانات في الإنتاج حساب SQL بصلاحيات أدنى، وليس Windows Authentication (انظر `sql/01-app-login.sql`).

## بيئة التشغيل

| المتغير | مطلوب | القيمة |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | نعم | `Production`. في غيرها يعمل Swagger والـ Migrations التلقائية |
| `ASPNETCORE_URLS` | حسب الاستضافة | العنوان الذي يستمع عليه التطبيق خلف الـ reverse proxy |
| `AllowedHosts` | موصى به | دومين الـ API بدل `*` الموجودة في `appsettings.json` |

## قاعدة البيانات

| المتغير | مطلوب | ملاحظات |
|---|---|---|
| `ConnectionStrings__Default` | نعم | حساب التشغيل (صلاحيات DML فقط). `Encrypt=True`، ولا `MultipleActiveResultSets` إطلاقاً (يرفضه التطبيق عند الإقلاع) |
| `SalesPdf__License` | حسب الترخيص | نوع ترخيص QuestPDF لإخراج الفواتير والقائمة. القيمة الافتراضية `Community`. اضبطها حسب ترخيص بيئة النشر. |

الـ Migrations لا تعمل تلقائياً في الإنتاج. تُطبَّق بالـ Bundle وبحساب منفصل يملك صلاحية تعديل الجداول (انظر `RUNBOOK.md`).

## التوكنات (`Jwt`)

| المتغير | مطلوب | الافتراضي | ملاحظات |
|---|---|---|---|
| `Jwt__SigningKey` | نعم | بلا | 32 حرفاً على الأقل، عشوائي، سري. تغييره يبطل توكنات الدخول الحالية (مدتها 30 دقيقة) فيعيد المستخدمون الدخول أو التجديد |
| `Jwt__Issuer` | لا | `Elmahata` | |
| `Jwt__Audience` | لا | `Elmahata.Clients` | |
| `Jwt__RefreshTokenDays` | لا | `14` | من 1 إلى 365 |

توليد مفتاح (PowerShell):

```powershell
$b = New-Object byte[] 48
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b)
[Convert]::ToBase64String($b)
```

## حساب الصاحب (`Seed`)

| المتغير | مطلوب | الافتراضي | ملاحظات |
|---|---|---|---|
| `Seed__Enabled` | لا | `true` | الـ Seeder يعمل عند كل إقلاع ويضيف الناقص فقط |
| `Seed__Owner__FullName` | عند عدم وجود صاحب | بلا | |
| `Seed__Owner__UserName` | عند عدم وجود صاحب | بلا | |
| `Seed__Owner__Password` | عند عدم وجود صاحب | بلا | سياسة كلمة المرور: 8–128 حرفاً بها حرف ورقم وتختلف عن اسم المستخدم |

بعد إنشاء حساب الصاحب في أول تشغيل، احذف `Seed__Owner__Password` من البيئة. لا حاجة له بعدها.

## الـ API

| المتغير | مطلوب | الافتراضي | ملاحظات |
|---|---|---|---|
| `Api__MinClientVersion` | لا | `1.0.0` | الأقل إصداراً يأخذ `426`. التغيير يتطلب إعادة تشغيل |

## السجلات (`Logs`)

| المتغير | مطلوب | الافتراضي | ملاحظات |
|---|---|---|---|
| `Logs__Folder` | لا | `logs` | مجلد قابل للكتابة لحساب التشغيل، خارج مجلد النشر يُفضَّل |
| `Logs__RetentionDays` | لا | `30` | 1 أو أكثر |
| `Logs__FileSizeLimitMb` | لا | `100` | حد ملف اليوم، 1 أو أكثر |

## حدود الطلبات (`RateLimits`) لكل IP في الدقيقة

| المتغير | الافتراضي |
|---|---|
| `RateLimits__LoginPerMinute` | `5` |
| `RateLimits__RefreshPerMinute` | `30` |
| `RateLimits__GeneralPerMinute` | `300` |

أجهزة المحل خلف IP واحد تتشارك حد الدخول. يُراجَع الرقم عند التشغيل الفعلي.

## CORS والـ Proxy

| المتغير | مطلوب | ملاحظات |
|---|---|---|
| `Cors__AllowedOrigins__0` | نعم للموقع | أصل الموقع بدون مسار ولا `/` في آخره، مثل `https://example.com`. القائمة الفارغة تمنع كل المتصفحات |
| `Proxy__KnownProxies__0` | عند وجود reverse proxy | عنوان الـ proxy. بدونه لا يُقرأ `X-Forwarded-*` فيظهر عنوان الـ proxy كعنوان كل المستخدمين ويتشاركون الحدود |

الـ Cookie بـ `SameSite=Strict`: الموقع والـ API لازم يكونان على نفس الدومين (أو نفس الموقع).

## ما ليس إعداداً

- مدة حفظ مفاتيح منع التكرار (7 أيام) وتنظيفها اليومي ثابتان في الكود.
- مدة توكن الدخول (30 دقيقة) ثابتة في الكود.
- حدود استيراد Excel (الملف حتى 5 ميجابايت و20,000 صف) ثابتة في الكود، والمجموعة 2 لم تضف أي متغير بيئة.

## Backend readiness B1 - secret storage and publish boundaries

- Configuration in the API uses the ASP.NET Core default sequence: base
  appsettings, environment-specific appsettings, Development user-secrets,
  environment variables, then command-line arguments (later sources override
  earlier ones). Never pass real credentials on a command line.
- The published application carries only the non-secret base appsettings.json;
  supply deployment overrides via the host environment or a managed secret
  store. Store local secrets in the API project's UserSecretsId, not the repo.
  .env files are not automatically loaded by the ASP.NET Core default builder.
- Server-only setting names (never put values in a frontend, public assets,
  diagnostics or source control): ConnectionStrings__Default,
  Jwt__SigningKey, Security__PiiEncryptionKey, Seed__Owner__Password,
  WebCustomerProof__Email__BearerToken, WebCustomerProof__Phone__BearerToken,
  WebContactDelivery__BearerToken. Provider endpoints are configuration, not
  authentication tokens; WebGoogle__ClientId is a public client identifier.
- Never place secret material under wwwroot, including in Development.
  Publish filtering is defense in depth, not a substitute for secure storage.
  Publish to a new empty directory, not on top of a previous release.
- Use the redacted Gitleaks history scan in CI and the synthetic publish-safety
  check. If a real secret is discovered, restrict access and revoke/rotate it
  in its issuer or secret store; do not paste it into a PR or report. Treat
  encryption-key rotation separately to avoid losing access to encrypted data.
- B2 reviews provider startup validation and the operational rotation procedure.

## Backend readiness G2 - SQL transport

- Deploy the API with Production (or Staging), never Development or Testing.
  Configure the runtime and separate migration identity connections with
  `Encrypt=True;TrustServerCertificate=False;PersistSecurityInfo=False`.
  SqlClient 6.1 defaults to mandatory encryption; make it explicit in deployment.
  `Encrypt=Strict` is supported only with a compatible TDS 8.0 server.
- Provision a valid SQL Server TLS certificate, with the SQL hostname in its
  SAN and a trusted issuing chain in the API and migration runner trust stores.
  Prefer TCP and a DNS hostname matching the certificate. Do not bypass certificate
  errors. Keep certificate private keys and connection secrets out of source control.
- Startup rejects optional encryption, certificate trust bypass, persisted security
  info and LocalDB in deployed environments. Context creation rechecks transport
  if configuration changes. Development and Testing retain the isolated local SQL
  workflow; the EF design-time tooling retains its local no-I/O fallback. Operators
  must supply the verified connection settings explicitly to the migration runner.
- Deployment gate (not established by TestServer): connect with each dedicated identity
  over the actual network, verify encryption (the current session's encrypt_option
  in sys.dm_exec_connections), and verify that an invalid/untrusted certificate or
  wrong expected hostname fails in a disposable staging environment. Rotate the
  server certificate with the new chain already trusted. Never log credentials.

## Backend readiness G1 - runtime SQL identity

- Use a dedicated SQL login/user for runtime operations, not a database owner
  or member of database/server roles. Provision after migrations with a
  separate operator. The migration metadata rejects runtime inserts, updates
  and deletes; all 39 history tables must allow SELECT/INSERT and reject
  UPDATE/DELETE. The final SQL permission gate fails deployment if the
  tested effective permissions differ.
- The integration test uses a transactional database-only principal without a
  server login; actual login privileges, TLS certificate validation, backup
  protection and restore/reconciliation must still be rehearsed separately.
- Existing elevated runtime identities must be reviewed and replaced or
  stripped of excess rights by the operator before reapplying the script.
  Do not grant broader access to bypass a failed check.

## Backend readiness F5 - upload boundaries

- Image preflight enforces existing per-purpose byte limits, dimensions up
  to 4096 x 4096 and 16,777,216 pixels. PNG uses chunk CRCs and bounded
  scanline inflation; JPEG checks frame/scan boundaries; supplier WebP is
  restricted to static images. This is container preflight, not a proof of
  decoder correctness. Keep native dependencies patched and resource limits
  enforced at the hosting level. Existing malformed stored logos may need
  replacement; no stored rows are rewritten. Payment evidence remains private.
- Excel upload remains 5 MiB compressed, with at most 4096 ZIP entries, 64 MiB
  per expanded entry and 128 MiB total expanded data before ClosedXML loads it.
  Workbooks exceeding these limits are rejected; split large workbooks.

## Backend readiness F4 - outbound destinations

- For each enabled gateway, configure its exact public DNS hostname separately:
  WebCustomerProof__Email__AllowedHost, WebCustomerProof__Phone__AllowedHost,
  WebContactDelivery__AllowedHost. Use the hostname alone (no scheme, wildcard,
  port or path). The Endpoint must match it, use HTTPS port 443, and retain the
  B2 URL restrictions. To disable a gateway, clear Endpoint, BearerToken and
  AllowedHost. Do not add internal gateway exceptions; staging must validate
  the approved public destination and the provider contract.
- Direct outbound connections reject private, special and mixed DNS answers and
  connect to the validated IP while preserving TLS hostname verification.
  No redirects, cookies or automatic forward proxies. Deploy an egress firewall
  as defense in depth; local DNS, routing and cloud-specific destinations must
  be verified in the actual hosting environment. A proxy-only host requires an
  explicitly reviewed egress design, not a bypass of these checks.
- Gateway responses use headers-only completion; no response body is read.
  Google identity metadata and JWKS are confined to the two fixed HTTPS
  documents, with a 10-second timeout and a 1 MiB response buffer limit.
  Confirm Google's current discovery contract in protected staging before use.

## Backend readiness B2 - startup validation and rotation

- Startup checks effective JWT and PII key settings before seeding, and validates
  the SQL connection string syntax, explicit server/database and disabled MARS
  without opening a connection. No setting value appears in validation errors.
- Optional email proof, phone proof and contact delivery integrations remain
  disabled if both Endpoint and BearerToken are absent/empty. If configured,
  Endpoint must be an absolute HTTPS URL without user info, query or fragment.
  Keep credentials in BearerToken, not in URLs (including URL paths).
  BearerToken is optional for a separately authenticated gateway; if supplied it
  must be a valid bearer credential. HTTP redirects are not followed and gateway
  request/response headers are redacted from HttpClient logging. The runtime
  revalidates settings before sending, including after configuration changes.
- WebGoogle__ClientId is optional; if present it must be a Google OAuth client
  identifier ending in .apps.googleusercontent.com. It is not a secret.
- In production, keep SQL transport encryption and certificate verification
  enabled as described above. Verify the actual network, certificates, provider
  credentials and successful delivery in a protected staging environment.
  Startup validation is offline and cannot prove reachability or credential validity.
- Use the hosting secret store for values; restrict read/write permissions and
  never print the full effective configuration or user-secrets list in logs.
- Rotation procedure: identify affected credential and consumers, create a
  replacement in the issuer, update the secret store, restart affected instances,
  test the relevant workflow without logging credentials, revoke the old
  credential and verify it no longer works. If a leak is confirmed revoke
  immediately, coordinate downtime if needed, document only identifiers and
  timestamps, and review issuer/audit logs. SQL credentials need a least-privilege
  replacement login; JWT key replacement invalidates existing signed access
  tokens and requires a coordinated session/re-login plan.
- Do NOT rotate Security__PiiEncryptionKey by simply replacing its value:
  encrypted records require the old key. Back up encrypted data and plan a
  separately reviewed re-encryption/key-version migration with rollback and a
  restore rehearsal before changing the PII key. Preserve the shared Data
  Protection key ring across instances and deployments as required by WEB-REVIEWS.md.
- No actual secret was rotated or provider contacted by this phase.

## Browser authentication and Data Protection (C4)

- Staff and customer refresh cookies remain host-only, Secure, HttpOnly and
  SameSite=Strict, scoped to their respective auth routes. The guest cookie
  remains host-only, Secure and HttpOnly on /api/v1/store. Send
  X-Client-Type: web for cookie-based mutations. Use same-site HTTPS hosts.
- Unsafe requests to /api/v1/auth and /api/v1/store with an Origin must match
  the API origin or an exact Cors:AllowedOrigins entry; a same-site/cross-site
  Fetch Metadata request without Origin is rejected. Native clients without
  these browser headers retain their existing authentication. Browser CORS,
  cookie scope and the custom header remain separate defenses. Verify real
  domains, proxy forwarding and preflight in staging before deployment.
- Production now requires DataProtection__KeyDirectory (existing absolute
  directory), DataProtection__ApplicationName (stable per environment),
  DataProtection__CertificatePath (absolute password-protected RSA PFX file),
  and DataProtection__CertificatePassword (secret provider). Use a restricted,
  durable directory outside the deployment, repo and public files; share it
  between instances of the same environment only. Restrict PFX/key-directory
  access to the service identity, keep certificate backups separately and
  never publish them. The explicitly configured ring encrypts new keys at rest.
  Do not reuse a plaintext ring. Retain old keys and decryption certificates
  for rotation; coordinate certificate migration before switching profiles.
- Changing a previously unconfigured key ring/app discriminator can invalidate
  existing protected phone-review codes. Plan cutover after expiry or reissue
  the codes; never delete keys to force rotation. Real host permissions,
  key recovery and certificate rotation still require deployment rehearsal.
- Login already issues fresh independent account session secrets. A confirmed
  cart merge requires current versions of both carts; guest order access is
  deliberately retained, and replay is scoped to the original account.


## HTTPS and response headers (E1)

- Development HTTP and Swagger remain development-only. Never deploy with
  ASPNETCORE_ENVIRONMENT=Development or Testing. Testing permits in-process
  synthetic HTTP for integration tests; it is not a deployment mode.
- In deployed environments HTTPS redirection remains enabled. Configure the
  public HTTPS port (HTTPS_PORT, normally 443) or terminate HTTPS at a trusted
  reverse proxy with the correct X-Forwarded-Proto. If redirection cannot
  determine a port and the request remains HTTP, the API returns 400
  https_required before controllers, including health endpoints. Configure
  monitoring through HTTPS or the trusted proxy accordingly.
- HSTS uses the framework policy and is preserved on HTTPS error responses;
  API CSP remains default-src 'none'; frame-ancestors 'none'. nosniff,
  DENY and no-referrer remain on API responses. Swagger is not exposed in
  Production. Angular needs its own CSP independently of the API.
- TLS termination, real DNS/certificates, proxy isolation, AllowedHosts and
  browser preflight must be verified in a deployment rehearsal; TestServer
  assertions do not establish actual transport encryption.

### E2 - CORS and trusted forwarding
- Configure exact HTTPS browser origins (no wildcard, path, query, fragment or user information).
  Empty is valid for same-origin browser traffic or native clients. Local HTTP origins are
  permitted only in Development or Testing.
- Browser CORS methods: GET, HEAD, POST, PUT, DELETE. Request headers: Accept,
  Authorization, Content-Type, Idempotency-Key, X-Client-Type, X-Client-Version,
  X-Correlation-Id, X-Order-Grant. Credentials are allowed only for listed origins. Response headers
  exposed to JavaScript: X-Correlation-Id, Retry-After, Content-Disposition.
- Configure the immediate trusted TLS proxy's explicit IP through Proxy__KnownProxies__0
  (additional entries are indexed). The API consumes one hop of X-Forwarded-For and
  X-Forwarded-Proto only; it does not trust forwarded host. The proxy must remove
  client-supplied forwarding headers and write authoritative values. Do not enable
  ASPNETCORE_FORWARDEDHEADERS_ENABLED (automatic forwarding).
- Restrict public access to the proxy, configure the actual AllowedHosts, HTTPS origin
  and proxy IP at deployment, and verify preflight and credentialed requests from the
  deployed frontend. In-process tests do not prove the real proxy or browser setup.

### E3 - Request budgets
- Early IP limits retain 5 login/proof/contact requests, 30 refresh/logout requests,
  and 300 general requests per minute by default. Staff and customer sign-in/proof
  operations share the existing login budget. IPv4-mapped IPv6 uses the IPv4 bucket.
- RateLimits__IdentityPerMinute (default 300) is an additional budget per validated
  staff user or customer account, independent of client IP and session/token.
  Customer cart/order actions using optional customer authentication also use it.
  Anonymous/guest traffic still uses the early IP budget; no raw tokens or contact data
  are used as keys. Staff and customer namespaces are separate.
- Limits are fixed-window, per process, with no waiting queue. A refusal returns 429,
  Retry-After, no-store and the normal problem envelope. CORS allows listed browser
  origins to read Retry-After. Shared NAT addresses still share the early IP budget.
- These values are initial configuration, not capacity claims. Measure shared-network
  workloads and expensive search, report/export, upload and proof flows in isolated
  load tests before tuning specific budgets. For multiple API replicas enforce a
  shared/edge budget as well; process-local counters do not provide cluster-wide limits.
