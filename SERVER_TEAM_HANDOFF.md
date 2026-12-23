# سند تحویل به تیم سرور ـ InsuranceClaims نسخهٔ ۱

تاریخ: ۲۰۲۶-۱۲-۲۳. کد مبنا: کامیت `eebc861e533e4e153c310e19bf9072de084e5217`. کامیت نهایی فقط همین سند را به آن اضافه کرده است.

این سند همراه سورس تحویل می‌شود و برای نصب کافی است. هر نشانی فایل نسبت به ریشهٔ همین بسته است. اگر در توضیحات کد به پوشهٔ `docs` یا شناسه‌هایی مثل `ADR-…` اشاره شده، به آن‌ها نیاز ندارید.

## ۱. وضعیت در یک نگاه

**برنامه ساخته، منتشر و با پایگاه داده اجرا می‌شود، اما هنوز آمادهٔ بهره‌برداری نیست.** بدون موارد زیر حتی ورود به سامانه ممکن نیست یا فقط یک نفر می‌تواند وارد شود:

| # | مانع | نتیجهٔ فعلی در Production | بخش |
|---|---|---|---|
| ۱ | ارسال واقعی کد یک‌بارمصرف (OTP) | ورود با ۵۰۳ رد می‌شود. ساخت مدیر نخست هم ممکن نیست | ۷-۱ |
| ۲ | CAPTCHA واقعی | ورود کارکنان با ۵۰۳ رد می‌شود | ۷-۳ |
| ۳ | ساخت حساب کارکنان و بازنشانی رمز | فقط یک حساب (مدیر نخست) قابل ساخت است | ۷-۴ |
| ۴ | ساخت مدیر سراسری پلتفرم | هیچ مسیری در محصول ندارد | ۷-۵ |
| ۵ | سقف درخواست ورود پشت پراکسی | همهٔ کاربران با هم ۱۰ درخواست در دقیقه دارند | ۷-۶ |
| ۶ | ذخیرهٔ خصوصی فایل، اسکن بدافزار و حلقهٔ کلید | بارگذاری فایل رد می‌شود | ۷-۷ |
| ۷ | ۱۹ مرجع تأیید بیمه‌ای، مالی و هویتی | ارجاع به بیمه‌گر، مبلغ، پرداخت، خاتمه و ثبت شخصی بسته‌اند | ۷-۱۱ |
| ۸ | شواهد پذیرش روی سرور مقصد | انتشار مجاز نیست | ۷-۱۲ |

رفتار «بسته» عمدی است. هیچ گیتی را با پاسخ ثابت `true` یا پیاده‌سازی ساختگی باز نکنید.

## ۲. معماری و پیش‌نیازها

یک برنامهٔ ASP.NET Core که API و رابط Blazor WebAssembly را با هم ارائه می‌دهد، ده ماژول داخلی و یک پایگاه SQL Server.

| مسیر | محتوا |
|---|---|
| `src/Web/InsuranceClaims.Host` | برنامهٔ اجرایی، اتصال سرویس‌ها، امنیت، فرمان‌های مدیریتی |
| `src/Web/InsuranceClaims.Client` | رابط کاربری فارسی |
| `src/Modules/*` | ماژول‌ها: Iam هویت، Org سازمان، Case پرونده، Asm ارزیابی، Doc فایل، Clm خسارت و مالی، Cfg تنظیمات، Ntf اعلان، Aud ممیزی، Rpt گزارش |
| `tools/PrivatePdf` | فرایند جداگانهٔ ساخت PDF (اختیاری) |
| `tools/NeshanFrame` | صفحهٔ قاب نقشهٔ نشان (اختیاری) |
| `tests` | آزمون‌ها |
| `scripts` | اسکریپت‌های توسعه و آزمون. برای نصب Production لازم نیستند |

| نیاز | نسخه |
|---|---|
| .NET SDK برای ساخت | دقیقاً `10.0.403` (در `global.json` قفل است) |
| روی سرور | ASP.NET Core Hosting Bundle نسخهٔ 10.0، ترجیحاً `10.0.15` یا وصلهٔ جدیدتر |
| سیستم‌عامل | Windows Server. فرمان ثبت دامنه، گواهی حلقهٔ کلید و کارگر PDF به Windows وابسته‌اند |
| پایگاه داده | SQL Server 2019 با سطح سازگاری ۱۵۰ |
| `sqlcmd` | برای اعمال اسکریپت پایگاه |
| اینترنت هنگام ساخت | `api.nuget.org` و `data.nuget.org`. بسته‌ها با فایل قفل و امضا کنترل می‌شوند |
| فقط برای آزمون مرورگر | Node.js ۲۲، ۲۴ یا ۲۶ و Google Chrome |

## ۳. ساخت و انتشار

در PowerShell، از ریشهٔ بسته:

```powershell
dotnet restore InsuranceClaims.slnx --locked-mode
dotnet build InsuranceClaims.slnx -c Release --no-restore
dotnet publish src/Web/InsuranceClaims.Host/InsuranceClaims.Host.csproj -c Release --no-restore -o artifacts/publish
```

پس از هر دستور `$LASTEXITCODE` باید صفر باشد. خروجی `artifacts/publish` همان چیزی است که روی سرور کپی می‌شود و `web.config` مناسب IIS را هم دارد. بسته‌های NuGet در `.setup/packages` همین پوشه ذخیره می‌شوند.

## ۴. تنظیمات و رازها

جداکنندهٔ متغیر محیطی دو زیرخط است: `Authentication:OtpKey` می‌شود `Authentication__OtpKey`. مقدار هیچ رازی در بسته نیست و نباید در `appsettings.json`، `web.config` داخل Git، خط فرمان یا لاگ نوشته شود. رازها را از مخزن راز سازمان به حساب سرویس تزریق کنید (در IIS: متغیرهای محیطی Application Pool).

### ۴-۱. الزامی

| نام | راز؟ | توضیح |
|---|---|---|
| `ConnectionStrings__InsuranceClaims` | اگر رمز دارد، بله | Windows Authentication، `Encrypt=True` و `TrustServerCertificate=False` |
| `Authentication__OtpKey` | بله | Base64 تصادفی، حداقل ۳۲ بایت |
| `Identity__PhoneProtectionKey` | بله | Base64 تصادفی، حداقل ۳۲ بایت، متفاوت با کلید بالا. **اگر گم یا عوض شود، شماره‌های ذخیره‌شده دیگر خوانده نمی‌شوند** |
| `ASPNETCORE_ENVIRONMENT` | خیر | `Production`. هرگز روی سرور `Development` نباشد |
| `TenantRouting__SharedHosts` | خیر | نام دامنه‌های مشترک، دقیق، بدون پورت، جدا با `;`. اگر تنظیم نشود فقط `localhost` پذیرفته است |
| `KeyRing__Directory` | خیر | مسیر مطلق پوشهٔ موجود، خارج از پوشهٔ برنامه |
| `KeyRing__Thumbprint` | خیر | اثر انگشت ۴۰ رقمی گواهی رمزگذاری کلیدها |
| `KeyRing__ApprovalId` | خیر | UUID غیرصفر مرجع تأیید داخلی شما |

ساخت یک کلید (خروجی را مستقیم در مخزن راز بگذارید):

```powershell
$b = New-Object byte[] 32
$g = [Security.Cryptography.RandomNumberGenerator]::Create(); $g.GetBytes($b); $g.Dispose()
[Convert]::ToBase64String($b)
```

برنامه بدون `KeyRing__*` هم بالا می‌آید و **هشداری نمی‌دهد**، ولی کلید کوکی‌ها ممکن است با هر راه‌اندازی از بین برود. در Production آن را الزامی بدانید.

### ۴-۲. مسیر نصب، پراکسی و کارگر صف

| نام | توضیح |
|---|---|
| `TenantRouting__PathBase` | خالی برای ریشه یا مثلاً `/insuranceclaims`. با `/` شروع شود و با `/` تمام نشود |
| `TenantRouting__ProxyHost` | نام Host داخلی که پراکسی به برنامه می‌فرستد. با دامنهٔ مشترک یکی نباشد |
| `TenantRouting__TrustedProxies__0`، `__1` و … | IP دقیق پراکسی. این مورد و `ProxyHost` فقط با هم معتبرند |
| `ForwardedHeaders_Enabled` | تنظیم نکنید. `true` مانع شروع برنامه می‌شود |
| `Outbox__DispatchEnabled` | `true` برای اعلان درون‌برنامه‌ای و پیامک کاری. بدون آن هیچ اعلانی ساخته نمی‌شود |

### ۴-۳. سرویس‌های بیرونی

برای هر یک از `Otp`، `Captcha`، `Sms`، `Storage`، `Scanner` و `Reports`:

| نام | راز؟ | قاعده |
|---|---|---|
| `Providers__X__Enabled` | خیر | `true` فقط پس از آماده‌بودن سرویس |
| `Providers__X__Origin` | خیر | مانند `https://otp.example.ir`، فقط HTTPS، نام DNS، پورت ۴۴۳، بدون مسیر |
| `Providers__X__Token` | بله | ۳۲ تا ۵۱۲ نویسه از حروف و ارقام لاتین و `-` `_` `.`، برای هر سرویس متفاوت |
| `Providers__X__ApprovalId` | خیر | UUID غیرصفر مرجع تأیید داخلی |

| تنظیم تکمیلی | توضیح |
|---|---|
| `Providers__Captcha__FrameOrigin` | مبدأ HTTPS صفحهٔ CAPTCHA، جدا از دامنهٔ برنامه و نقشه |
| `Neshan__Enabled`، `Neshan__ApprovalId`، `Neshan__FrameOrigin`، `Neshan__RequestsPerDay` | نقشهٔ نشان. سقف روزانه برای هر فرایند است |
| `Neshan__SearchApiKey`، `Neshan__ReverseApiKey` | راز. کلیدهای سمت سرور نشان |
| `Reports__Excel__ApprovalId`، `Reports__Pdf__ApprovalId`، `Reports__Counts__ApprovalId` | مجوز جدا برای هر خروجی |
| `Reports__Pdf__Worker`، `Reports__Pdf__Sha256` | مسیر مطلق `PrivatePdf.exe` و هش SHA-256 آن با حروف بزرگ |

سرویسی که `Enabled=true` باشد ولی تنظیم ناقص داشته باشد، عمداً جلوی شروع برنامه را می‌گیرد.

### ۴-۴. برند (اختیاری)

`Branding__ProductName`، `Branding__LogoPath`، `Branding__PrimaryColor`، `Branding__AccentColor` و برای هر کارگزاری `Branding__Brokerages__{key}__OrganizationId` به‌همراه همان چهار کلید. `{key}` نشانی `/b/{key}/sign-in` را می‌سازد (حروف کوچک، رقم و خط تیره).

### ۴-۵. ممنوع در Production

`Authentication__UseDevTestCaptcha`، `Authentication__UseDevConsoleOtp`، `Authentication__UseDevelopmentOtpSink`، `Files__UseDevLocalStore` و `Files__UseDevScanner`. اگر هرکدام خارج از Development روشن باشد، برنامه شروع نمی‌شود. این را روی خروجی انتشار آزمودیم.

## ۵. پایگاه داده

### ۵-۱. ساخت و Migration

برنامه هنگام شروع Migration اجرا نمی‌کند و فرمان `migrate-database` در Production رد می‌شود. مسیر درست، تولید اسکریپت و اجرای آن توسط DBA است:

```powershell
# فقط متن تولید می‌کند و به پایگاه وصل نمی‌شود
dotnet artifacts/publish/InsuranceClaims.Host.dll script-database | Set-Content -Encoding UTF8 schema.sql
Get-FileHash schema.sql -Algorithm SHA256
```

```sql
CREATE DATABASE InsuranceClaims;
ALTER DATABASE InsuranceClaims SET COMPATIBILITY_LEVEL = 150;
ALTER DATABASE InsuranceClaims SET RECOVERY FULL; -- مدل بازیابی را DBA مطابق RPO تعیین کند
```

```powershell
sqlcmd -S '<server>' -d InsuranceClaims -E -N -b -I -f 65001 -i schema.sql
if ($LASTEXITCODE) { throw 'Schema failed' }
```

- **گزینهٔ `-I` الزامی است.** بدون آن اسکریپت با خطای 1934 (`QUOTED_IDENTIFIER`) نیمه‌کاره می‌ماند. `-b` هم اجرا را با اولین خطا متوقف می‌کند.
- نتیجهٔ درست: ۷۸ جدول و ده جدول تاریخچه به نام `{Iam,Org,Cfg,Case,Asm,Doc,Clm,Aud,Ops,Ntf}_MigrationsHistory`. اسکریپت هیچ دادهٔ نمونه یا حسابی نمی‌سازد.
- اجرای دوبارهٔ همان فایل بی‌خطر است. هر دو اجرا روی پایگاه تازه در LocalDB (سطح ۱۵۰) موفق بود. روی SQL Server 2019 شما اجرا نشده است.
- برای ارتقا، پیش از اجرا پشتیبان بگیرید و اول روی یک نسخهٔ جدا امتحان کنید. کل اسکریپت یک تراکنش واحد نیست.

### ۵-۲. حساب‌ها و مجوزها

دو حساب جدا بسازید: حساب Migration (دارای حق تغییر ساختار، فقط هنگام نصب) و حساب اجرای برنامه (بدون DDL و بدون نقش سرور). مجوز پیشنهادی حساب اجرا، پس از ساخت جدول‌ها:

```sql
CREATE LOGIN [DOMAIN\svc-insuranceclaims] FROM WINDOWS;
CREATE USER [svc_insuranceclaims] FOR LOGIN [DOMAIN\svc-insuranceclaims] WITH DEFAULT_SCHEMA = dbo;
CREATE ROLE ic_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo TO ic_app;
DENY UPDATE, DELETE ON dbo.Aud_AuditEnvelope TO ic_app;
DECLARE @deny nvarchar(max) = N'';
SELECT @deny += N'DENY INSERT, UPDATE, DELETE ON dbo.' + QUOTENAME(name) + N' TO ic_app;'
FROM sys.tables WHERE name LIKE N'%[_]MigrationsHistory';
EXEC sys.sp_executesql @deny;
ALTER ROLE ic_app ADD MEMBER [svc_insuranceclaims];
```

درستی این مجوزها روی پایگاه بررسی شد، ولی کل برنامه با چنین حسابی آزموده نشده است. آن را در محیط آزمایشی خود تأیید کنید. جدول ممیزی یک Trigger هم دارد که ویرایش و حذف را رد می‌کند. آن را غیرفعال نکنید.

### ۵-۳. مدیر نخست کارگزاری

پس از آماده‌شدن OTP واقعی، روی سرور و در ترمینال تعاملی، با همان متغیرهای محیطی برنامه:

```powershell
dotnet InsuranceClaims.Host.dll bootstrap-first-admin
```

فرمان نام پایگاه را تأیید می‌گیرد، سپس نام کارگزاری، شناسهٔ ورود، رمز (۱۲ تا ۱۲۸ نویسه) و موبایل را می‌پرسد و کد را پیامک می‌کند. حساب، کارگزاری و دو نقش «مدیر کارگزاری» و «کارگزار» در یک تراکنش همراه ممیزی ساخته می‌شوند. **فقط یک بار اجرا می‌شود.** نبود OTP، نبود کلیدها یا ورودی هدایت‌شده باعث رد آن است.

## ۶. میزبانی

### ۶-۱. IIS

- Hosting Bundle را نصب کنید. Application Pool با `No Managed Code` و حساب سرویس اختصاصی.
- `Start Mode = AlwaysRunning` و `Idle Time-out = 0`. وگرنه کارگرهای اعلان و پیامک با خواب برنامه متوقف می‌شوند.
- حساب سرویس روی پوشهٔ برنامه فقط حق خواندن و اجرا داشته باشد.
- هر انتشار `web.config` را بازنویسی می‌کند. تنظیم‌ها را در Application Pool نگه دارید.
- برنامه به‌تنهایی Windows Service نیست. برای اجرای Kestrel بدون IIS باید ابزار مدیریت سرویس خودتان را به کار ببرید.

### ۶-۲. دامنه و TLS

برنامه Host هر درخواست را بررسی می‌کند. Host ناشناخته رد می‌شود. سه حالت:

1. **دامنهٔ مشترک.** نام دقیق در `TenantRouting__SharedHosts`. کارگزاری‌ها از `/b/{key}/sign-in` وارد می‌شوند.
2. **پشت پراکسی.** پراکسی هدرهای `Forwarded`، `X-Forwarded-*` و `X-Original-*` کاربر را حذف کند، Host داخلی را برابر `ProxyHost` بفرستد و دقیقاً یک `X-Forwarded-Host` (دامنهٔ عمومی) و یک `X-Forwarded-Proto: https` بسازد. پورت داخلی فقط از پراکسی در دسترس باشد. **پیش از این حالت بند ۷-۶ را بخوانید.**
3. **دامنهٔ اختصاصی کارگزاری.** در اتصال مستقیم، نام TLS (SNI) باید با Host یکی باشد. این حالت روی IIS آزموده نشده است. اگر پاسخ `tenant_host_unavailable` گرفتید از حالت پراکسی استفاده کنید.

ثبت دامنهٔ اختصاصی با `manage-tenant-domain` انجام می‌شود. اجراکننده باید عضو گروه محلی ویندوز `InsuranceClaims Deployment Administrators` باشد:

1. `register` دامنه را غیرفعال ثبت می‌کند و `inspect` نسخهٔ آن را نشان می‌دهد.
2. DNS، گواهی و مسیریابی را بررسی کنید.
3. تأیید را در `appsettings.json` کنار برنامه بنویسید (متغیر محیطی پذیرفته نیست) و `activate` را اجرا کنید:

```json
"TenantDeployment": { "Approvals": { "claims.example.ir": {
  "TenantId": "<شناسهٔ Tenant>", "PathBase": "", "Version": "<خروجی inspect>",
  "Reference": "<UUID مرجع تغییر>", "DomainChecked": true, "HttpsChecked": true, "RoutingChecked": true } } }
```

گواهی معتبر، تمدید خودکار، هدایت HTTP به HTTPS و هدر HSTS بر عهدهٔ IIS یا پراکسی است. خود برنامه این دو را انجام نمی‌دهد، اما مسیرهای `/api/auth` روی HTTP را رد می‌کند و همهٔ کوکی‌ها `Secure` هستند.

### ۶-۳. نصب زیر مسیر

`TenantRouting__PathBase=/insuranceclaims` را تنظیم کنید. در IIS یک Application با همین نام و همین بزرگی و کوچکی حروف بسازید. پراکسی باید مسیر کامل را بدون حذف پیشوند بفرستد. در هر دامنه فقط یک نصب از برنامه پشتیبانی می‌شود، چون کوکی‌ها روی `/` هستند.

### ۶-۴. فایل‌ها

فایل‌ها در پایگاه یا پوشهٔ وب ذخیره نمی‌شوند. برنامه آن‌ها را رمز می‌کند و به سرویس ذخیرهٔ شما می‌فرستد (بند ۷-۷). حداکثر هر فایل ۱۰ مگابایت و نوع‌های مجاز PDF، JPEG و PNG است. محدودیت اندازهٔ درخواست پراکسی را کمتر از ۱۱ مگابایت نگذارید.

## ۷. کارهای باقی‌مانده

### ۷-۱. OTP واقعی با کاوه‌نگار ـ مانع

کد ساخت، انقضا، شمارش خطا و مصرف یک‌بار آماده است. فقط ارسال کم است.

| موضوع | جزئیات |
|---|---|
| رابط | `IOtpTransport` در `src/Modules/InsuranceClaims.Modules.Iam/Contracts/AuthenticationProviders.cs` |
| امضا | `Task SubmitAsync(string destination, string code, DateTimeOffset expires, CancellationToken token)` |
| محل کلاس جدید | `src/Web/InsuranceClaims.Host/Providers/`، کنار `OtpTransport` در `Authentication.cs` |
| محل ثبت | `ProviderSetup.Add` در `src/Web/InsuranceClaims.Host/Providers/ProviderSetup.cs` |
| اتصال به ورود | خودکار. اگر `IOtpTransport` ثبت باشد، `IamModule.cs` آن را با `ProtectedDelivery` به کار می‌گیرد |
| ورودی | `destination` به شکل `+989…` است، کد شش رقمی و پنج دقیقه معتبر است |
| موفق | برگشت عادی. هر چیز دیگر باید `InvalidOperationException` بدهد تا کد باطل و پاسخ ۵۰۳ شود |

دو راه دارید:

- **الف (پیشنهاد ما): Adapter مستقیم.** متد `verify/lookup` کاوه‌نگار با الگوی تأییدشدهٔ دارای `%token`:

```csharp
internal sealed class KavenegarOtpTransport(IHttpClientFactory clients, string apiKey, string template) : IOtpTransport
{
    public async Task SubmitAsync(string destination, string code, DateTimeOffset expires, CancellationToken token)
    {
        string receptor = destination.StartsWith("+98", StringComparison.Ordinal)
            ? "0" + destination[3..] : "00" + destination[1..];
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            { ["receptor"] = receptor, ["token"] = code, ["template"] = template });
        using HttpResponseMessage response = await clients.CreateClient("kavenegar")
            .PostAsync($"https://api.kavenegar.com/v1/{apiKey}/verify/lookup.json", form, token);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("OTP submission not confirmed.");
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        if (body.RootElement.GetProperty("return").GetProperty("status").GetInt32() != 200)
            throw new InvalidOperationException("OTP submission not confirmed.");
    }
}
```

  این نمونه با کد فعلی کامپایل می‌شود ولی به کاوه‌نگار وصل نشده است. کلید کاوه‌نگار **داخل نشانی** است. پس HttpClient نام‌دار را مثل بقیهٔ سرویس‌ها با `.RemoveAllLoggers()`، بدون Redirect و Cookie، با مهلت ۵ ثانیه و `ActivityHeadersPropagator = null` ثبت کنید و نشانی خروجی را در پراکسی یا APM لاگ نکنید. ارسال خودکارِ دوباره نگذارید. نام پیشنهادی تنظیم‌ها: `Providers__Kavenegar__Enabled`، `Providers__Kavenegar__ApiKey` (راز) و `Providers__Kavenegar__OtpTemplate`. تنظیم ناقص باید مانند بقیه جلوی شروع را بگیرد.

- **ب: درگاه میانی.** سرویسی بسازید که `POST {Origin}/v1/otp` را با `Authorization: Bearer`، هدر `Idempotency-Key` و بدنهٔ `{destination, code, expires}` بگیرد و `200` با `{"status":"accepted"}` یا `"delivered"` برگرداند. در این حالت فقط تنظیم `Providers__Otp__*` لازم است و کد تغییر نمی‌کند.

آزمون‌ها را در `tests/InsuranceClaims.Integration.Tests/ProviderIntegrationTests.cs` کنار آزمون‌های فعلی اضافه کنید: موفق، خطای کاوه‌نگار، قطع و مهلت، و نبود کد و شماره در لاگ.

### ۷-۲. پیامک کاری با کاوه‌نگار

| موضوع | جزئیات |
|---|---|
| رابط | `ISmsGateway` در `src/Modules/InsuranceClaims.Modules.Ntf/Contracts/Notifications.cs`: `bool IsConfigured` و `Task SendAsync(SmsMessage message, CancellationToken cancellationToken)` |
| نمونهٔ موجود | `BusinessSms` در `src/Web/InsuranceClaims.Host/Providers/Authentication.cs` |
| ثبت | همان `ProviderSetup.Add`. هنگام روشن‌بودن `Outbox__DispatchEnabled`، ویژگی `SmsNotifications` هم مانند کد فعلی آماده اعلام شود |
| ورودی | موبایل `09…` و متن ثابت `SmsMessage.GenericNotice`. هیچ اطلاعات پرونده‌ای در پیامک نیست. متن را تغییر ندهید |
| خروجی | `message.Receipt` باید `Accepted`، `Delivered` یا `Failed` شود. اگر نتیجه معلوم نیست، استثنا بدهید تا `Unknown` بماند |
| جلوگیری از تکرار | `DeliveryId` یک UUID است ولی `localid` کاوه‌نگار عدد ۶۴ بیتی است. نگاشت ثابت و یکتا بسازید و برای پیگیری `Unknown` از `sms/statuslocalmessageid` استفاده کنید |

پیامک برای درخواست مدرک، تغییر پرداخت و خاتمه فرستاده می‌شود و مدیر سراسری باید ویژگی `SmsNotifications` را برای کارگزاری روشن کند. وضعیت `Accepted` خودکار به `Delivered` تبدیل نمی‌شود، چون پیگیری یا Webhook نوشته نشده است.

### ۷-۳. CAPTCHA واقعی ـ مانع

| موضوع | جزئیات |
|---|---|
| رابط | `ICaptchaVerifier` در `AuthenticationProviders.cs` (همان فایل OTP) |
| متد اصلی | `VerifyAsync(string response, string action, CancellationToken token)` با `action` برابر `signin` یا `fresh` |
| نمونهٔ موجود | `Captcha` در `Providers/Authentication.cs`، درگاه `POST {Origin}/v1/captcha/consume` |
| درخواست درگاه | `{response, action, host}` |
| پاسخ درگاه | `{"status":"consumed","action":…,"host":…,"issuedAt":…}`. `host` و `action` دقیق و زمان صدور در پنج دقیقهٔ اخیر |
| سمت مرورگر | صفحه‌ای در ریشهٔ `FrameOrigin` که با `#signin` یا `#fresh` باز می‌شود و با `postMessage` به مبدأ دقیق برنامه، `{action,type:"ready"}`، سپس `{action,type:"proof",token}` یا `{action,type:"error"}` می‌فرستد. کد گیرنده: `src/Web/InsuranceClaims.Host/wwwroot/provider-frames.js` |

هر توکن فقط یک بار پذیرفته شود، حتی با دو درخواست هم‌زمان. مقدار توسعهٔ CAPTCHA در این کلاس صریحاً رد می‌شود. این بررسی را حذف نکنید. تا پیش از تنظیم `FrameOrigin`، فرم ورود یک کادر متنی ساده نشان می‌دهد.

### ۷-۴. ساخت حساب کارکنان و بازنشانی رمز ـ مانع

مدیر کارگزاری فقط حسابی را به اعضا اضافه می‌کند که از قبل وجود دارد. فرمان‌های `create-staff-account` و `reset-staff-password` عمداً فقط در Development اجرا می‌شوند و API دعوت وجود ندارد. پس در Production بعد از مدیر نخست، حساب دیگری ساخته نمی‌شود و رمز فراموش‌شده برنمی‌گردد.

- **راه کوتاه:** اجازهٔ اجرای این دو فرمان در Production با کنترل دسترسی مشابه `TenantDomainDeploymentCommand.AuthorizedWindowsOperator` (عضویت در گروه محلی استقرار) و ترمینال تعاملی. فایل‌ها: `src/Web/InsuranceClaims.Host/Bootstrap/StaffAccountCommand.cs`، `StaffPasswordResetCommand.cs` و `OperatorCommands.cs`. تأیید موبایل با کد و ممیزی را حفظ کنید.
- **راه کامل:** API دعوت با تأیید موبایل، بر پایهٔ `IStaffEnrollment`.

روی سرور با تنظیم محیط `Development` این محدودیت را دور نزنید.

### ۷-۵. مدیر سراسری پلتفرم ـ مانع

بخش‌هایی مثل ساخت سازمان، تعیین مدیر سازمان، روشن‌کردن ویژگی‌ها، انتشار فهرست‌ها و صفحهٔ `platform/providers` فقط با نقش `PlatformSuperAdmin` کار می‌کنند. این نقش از جدول `Iam_PlatformRoleGrant` خوانده می‌شود و هیچ فرمان یا API برای ساخت آن نیست. رکورد به سه شناسهٔ مرجع نیاز دارد: `AuthorityDecisionId`، `OwnerApprovalEvidenceId` و `IdentityEvidenceId`.

پیشنهاد: یک فرمان مدیریتی یک‌بارمصرف مانند `FirstAdminBootstrap.cs`، با قفل پایگاه، ممیزی در همان تراکنش و این سه مرجع از مالک محصول. درج دستی SQL ممیزی ندارد و توصیه نمی‌شود. مدیر سراسری نمی‌تواند خودش را مدیر سازمان کند، پس حساب آن جدا باشد.

### ۷-۶. سقف ورود پشت پراکسی ـ پیش از راه‌اندازی با پراکسی

مسیرهای ورود برای هر IP ده درخواست در دقیقه می‌پذیرند (`AuthenticationPolicy.RequestsPerMinutePerAddress`). پشت پراکسی، IP همهٔ کاربران همان IP پراکسی است و `X-Forwarded-For` عمداً حذف می‌شود. در آزمون، از ۱۴ درخواست با ۱۴ نشانی متفاوت، چهار مورد ۴۲۹ گرفتند. در عمل چند کاربر هم‌زمان، یا یک مهاجم، ورود همه را می‌بندد.

اصلاح: در `src/Web/InsuranceClaims.Host/Security/TenantRequestRouting.cs`، فقط وقتی درخواست از `TrustedProxies` است، دقیقاً یک نشانی معتبر از `X-Forwarded-For` خوانده و در `http.Connection.RemoteIpAddress` گذاشته شود. نشانی باید از خود پراکسی بیاید، نه از هدر کاربر. آزمون جعل هدر هم لازم است. تا آن زمان، اتصال مستقیم به IIS این مشکل را ندارد. در کنار آن، محدودیت سمت پراکسی را هم بگذارید.

### ۷-۷. ذخیرهٔ فایل و اسکن ـ مانع بارگذاری مدرک

رابط‌ها `IPrivateFileStore` و `IFileScanner` در `src/Modules/InsuranceClaims.Modules.Doc/Contracts` و پیاده‌سازی موجود در `Providers/PrivateFiles.cs` است. قرارداد درگاه:

| سرویس | درخواست | پاسخ لازم |
|---|---|---|
| Storage | `PUT /v1/objects/{tenant}/{file}` با `If-None-Match: *` و محتوای رمزشده | `201`، بدون جایگزینی فایل موجود |
| Storage | `GET` همان مسیر | `200`، حداکثر ۱۱ مگابایت |
| Storage | `DELETE` همان مسیر | `204` |
| Scanner | `POST /v1/scan` با محتوای خام | `{"status":"clean" یا "infected","sha256":"<۶۴ رقم هگز بزرگ>","evidence":"<UUID بدون خط تیره>"}` |

شناسه‌های مسیر ۳۲ رقم هگز کوچک هستند. مهلت هر دو ۲۰ ثانیه است. Storage بدون `KeyRing` شروع نمی‌شود. فایل تا نتیجهٔ `clean` با همان هش، قرنطینه می‌ماند.

### ۷-۸. ارسال دوبارهٔ کد با شمارش معکوس

قاعدهٔ سرور موجود است: هر ۶۰ ثانیه یک کد و باطل‌شدن کد قبلی. چیزی که کم است:

- پاسخ `202` فقط `expiresAt` دارد. فیلدی مثل `resendAt` لازم است. مقدار آن در `AuthenticationChallenge.ResendEligibleAt` هست.
- پاسخ ۴۲۹ هدر `Retry-After` ندارد. رابط کاربری آماده است آن را نشان دهد.
- ورود شخصی با تکرار `POST /api/auth/personal/sign-in` کد تازه می‌گیرد. در ورود کارکنان برای کد تازه باید رمز و CAPTCHA دوباره وارد شود. یک مسیر مانند `POST /api/auth/staff/resend`، وابسته به کوکی همان مرحله، پیشنهاد می‌شود.
- نمایش شمارهٔ پوشیده (مثل `۰۹۱۲***۴۵۶۷`) فقط پس از تأیید رمز.

فایل‌ها: `Iam/Api/AuthEndpoints.cs` (رکورد `CodeSentResponse`)، `Iam/Authentication/OtpChallenges.cs`، `StaffSignIn.cs`، `PersonalSignIn.cs`، قرارداد `Host/wwwroot/openapi/auth.json`، و در رابط کاربری `Auth/AuthApi.cs`، `Pages/SignIn.razor` و `Portal/PersonalPortal.razor`.

### ۷-۹. تعداد کل در فهرست پرونده

`GET /api/cases` فقط `items` و `nextOffset` می‌دهد. فیلد `total` را با همان فیلترها به `CaseListResponse` در `src/Modules/InsuranceClaims.Modules.Case/Api/CaseEndpoints.cs` اضافه کنید، قرارداد `cases.json` را به‌روز کنید و در رابط کاربری `Cases/CaseApi.cs` (`CasePage`) و `Components/CaseList.razor` را تغییر دهید. `GET /api/cases/summary` همین حالا `total` را با همان فیلترها حساب می‌کند و منطق آن قابل استفاده است.

### ۷-۱۰. نقشه، گزارش و کارایی

- **نقشهٔ نشان (اختیاری):** `tools/NeshanFrame` را روی مبدأ HTTPS جدا بگذارید و `index.js` و `index.css` نسخهٔ رسمی SDK و `settings.json` با `appOrigin` و `mapKey` را اضافه کنید. حساب، تعرفه و مجوز تجاری احراز نشده است. نشانی دستی بدون نقشه کار می‌کند.
- **خروجی Excel و PDF:** بسته است تا مرجع مجوز (`POST {Origin}/v1/report-authority`) با `status` برابر `authorized` و همان `nonce` و `template` پاسخ دهد و ستون‌ها و ماسک هر نقش تصویب شود. برای PDF:

```powershell
dotnet restore tools/PrivatePdf --locked-mode
dotnet publish tools/PrivatePdf -c Release --no-restore -o artifacts/worker
& .\artifacts\worker\playwright.ps1 install chromium --only-shell
Get-FileHash .\artifacts\worker\PrivatePdf.exe -Algorithm SHA256
```

  مرورگر باید برای همان حساب سرویس نصب شود و دسترسی شبکهٔ این فرایند در سیستم‌عامل بسته باشد.
- **کارایی:** پرس‌وجوی اعلان همهٔ درخواست‌های خسارت یک کارگزاری را می‌خواند و با رشد داده کند می‌شود. سنجش زیر بار روی سرور واقعی انجام نشده است.

### ۷-۱۱. مراجع تأیید بیمه‌ای، مالی و هویتی

این ۱۹ رابط در کد تعریف شده‌اند ولی پیاده‌سازی ندارند. تا وقتی ثبت نشوند، عملیات مربوط با خطای ۴۰۹ یا معادل آن رد می‌شود. هرکدام اول به تصمیم و سند مرجع مسئول نیاز دارد و بعد به کد. مالک محصول باید این تصمیم‌ها را به شما بدهد.

| رابط | ماژول | عملیات بسته |
|---|---|---|
| `IPersonalRegistrationEvidence`، `IPersonalCaseEvidence` | Case | ثبت حادثه توسط شخص، دسترسی شخص به پرونده |
| `IRepresentationEvidence` | Case | نمایندگی و پیگیری نماینده |
| `ICaseClosureEvidence` | Case | خاتمهٔ پرونده |
| `IBodilyEvidence` | Asm | ارزیابی جانی |
| `IDocumentRequestReviewEvidence` | Doc | پذیرش پاسخ مدرک |
| `IRelationshipApprovalEvidence` | Org | تأیید رابطهٔ کارگزاری و بیمه‌گر، پیش‌نیاز ارجاع |
| `IInitialInsurerAdministratorEvidence` | Org | مدیر نخست بیمه‌گر |
| `IOrganizationReactivationEvidence` | Org | رفع تعلیق سازمان |
| `IClaimReferralEvidence` | Clm | ارجاع خسارت و پوشش |
| `IApprovedAmountEvidence`، `IAllocatedAmountEvidence`، `ICurrentRecipientEvidence` | Clm | مبلغ مصوب، سهم و گیرنده |
| `IVerifiedExternalPaymentEvidence`، `IPaymentChangeEvidence`، `IPaymentDiscrepancyEvidence` | Clm | ثبت، اصلاح و رفع مغایرت پرداخت |
| `IClaimCancellationAuthority`، `IClaimDispositionEvidence`، `IObjectionDeterminationEvidence` | Clm | لغو، تعیین تکلیف و اعتراض |

### ۷-۱۲. گیت‌های باز انتشار

این‌ها موارد باز ماتریس آمادگی انتشارند. از ۶۵ الزام، ۱ مورد در محدودهٔ شاهد خود تأیید شده، ۱۷ مورد کد دارد و پذیرش واقعی می‌خواهد و ۴۷ مورد بخش باز دارد.

**سرویس‌ها و زیرساخت**

| گیت | چه چیزی لازم است | مسئول پیشنهادی |
|---|---|---|
| C-01 پیامک و OTP | حساب، الگوی تأییدشده، آزمون موفق، خطا و قطع | سرور |
| C-02 CAPTCHA | سرویس، دامنهٔ مجاز، آزمون بازپخش | سرور |
| C-03 نقشه | مجوز تجاری، سهمیهٔ سخت، کلیدهای محدود | مالک و سرور |
| C-04 ذخیره و کلید | مخزن خصوصی، رمزگذاری، بازیابی، نگهداری | سرور و امنیت |
| C-05 اسکن | موتور به‌روز، آزمون فایل پاک، آلوده و قطعی | سرور و امنیت |
| C-06 صف و اعلان | مسئول رسیدگی به `Unknown` و آزمون توقف و راه‌اندازی | عملیات |
| C-07 گزارش | تصویب قالب، ستون، ماسک و قلم | مالک |
| D-01 پایگاه و بسته | اجرای اسکریپت و آزمون کامل روی SQL Server 2019 | DBA |
| D-02 دامنه و TLS | دو دامنه و دو مسیر، رد دسترسی متقاطع، تمدید گواهی | شبکه |
| D-03 پایش | مقصد هشدار، آستانه، ظرفیت، نگهداری لاگ | عملیات |
| D-04 پشتیبان و بازیابی | بازیابی واقعی هم‌زمان پایگاه، فایل و کلید. فرض اولیه RTO چهار ساعت و RPO یک ساعت، نیازمند تأیید | DBA و مالک |
| D-05 پذیرش عملیاتی | آزمون امنیت، بار، رقابت، جداسازی و امضای مالک خدمت | همه |

**تصمیم‌های تخصصی که مالک باید بگیرد**

| موضوع | الزام‌های وابسته (FR) |
|---|---|
| احراز هویت مستقل، نمایندگی، کم‌سن، شمارهٔ بازیافتی | 002، 004، 036 تا 038 |
| صلاحیت، فرم و گزارش جانی | 012 تا 016، 034، 048 تا 050 |
| افشا، نگهداری و حذف داده و مدرک | 005 تا 007، 018، 019، 028، 047 |
| پوشش، ارجاع و استحقاق گیرنده | 017، 020، 052 |
| اصلاح مبلغ و درخواست جایگزین | 051، 052، 054 |
| یکتایی رسید و مغایرت پرداخت | 020، 053، 065 |
| اعتراض و خاتمه | 021، 055 |
| تحویل بیمه‌گر، مقصد اشتباه و قطع رابطه | 032، 043 |
| تعلیق، تفویض و مدیر اولیه | 040 تا 042، 063 |
| تکراری، تعارض و مدرک دیرهنگام | 009، 010، 064 |
| کدها و فهرست‌های تخصصی، اعتبارسنجی همهٔ مبادی و نقشه | 003، 006، 007، 027، 033 |
| اعلان و رسید پیامک | 058 |
| جست‌وجو، داشبورد و خروجی | 060 تا 062 |
| دارایی و مجوز برند | 022، 056 |
| نقش پشتیبانی (مشروط به تصویب) | 044 |

الزام‌هایی که کد آن‌ها آماده است و فقط پذیرش روی مقصد می‌خواهند: 001، 008، 011، 023 تا 026، 029 تا 031، 035، 039، 045، 046، 054، 055 و 059.

## ۸. کلیدها و رازها

| مورد | اثر از دست رفتن | چرخش |
|---|---|---|
| `Identity__PhoneProtectionKey` | شماره‌ها خوانده نمی‌شوند، ورود با کد از کار می‌افتد | ابزار چرخش ندارد. عوض نکنید |
| `Authentication__OtpKey` | کدهای در جریان باطل می‌شوند | قابل تعویض در زمان کم‌تردد |
| پوشهٔ `KeyRing` و گواهی آن | نشست‌ها باطل و **فایل‌های ذخیره‌شده برای همیشه ناخوانا** می‌شوند | گواهی جدید اضافه کنید، گواهی و کلیدهای قدیم را نگه دارید |
| توکن سرویس‌ها و کلید کاوه‌نگار | قطع همان سرویس | در سرویس و برنامه با هم، سپس راه‌اندازی دوباره |

کلید خصوصی گواهی فقط برای حساب سرویس خوانا باشد و گواهی TLS سایت را برای این کار به کار نبرید. برای هر محیط کلید جدا بسازید. از هر کلید یک نسخهٔ آفلاین، جدا از پشتیبان پایگاه، نگه دارید. تغییر تنظیم‌ها نیازمند راه‌اندازی دوبارهٔ برنامه است.

## ۹. پشتیبان، پایش و بازگشت

**پشتیبان.** پایگاه، مخزن فایل، پوشهٔ `KeyRing`، گواهی و کلیدها باید به یک نقطهٔ زمانی سازگار برگردند. پشتیبان با `CHECKSUM` بگیرید و بازیابی واقعی را در محیط جدا تمرین کنید. در محیط تمرین، ارسال پیامک و کارگر صف خاموش باشد. تا امروز هیچ تمرین بازیابی انجام نشده است.

**سلامت.**

| نشانی | معنی |
|---|---|
| `/health/live` | فقط زنده‌بودن فرایند |
| `/health/ready` با ۵۰۳ `Unhealthy` | پایگاه در دسترس نیست |
| `/health/ready` با ۲۰۰ `Degraded` | کلید یا یکی از سرویس‌های OTP، CAPTCHA، ذخیره، اسکن، پیامک یا صف آماده نیست |
| `/health/ready` با ۲۰۰ `Healthy` | تنظیم‌ها کامل است. درستی تحویل واقعی را ثابت نمی‌کند |

مانیتور باید **متن** پاسخ را بخواند، نه فقط کد ۲۰۰. در این نشانی هم Host و مسیر نصب بررسی می‌شود. `KeyRing` در این کنترل نیست.

**لاگ.** خروجی کنسول به‌شکل JSON و UTC است. در IIS یا با `stdoutLogEnabled` موقت، یا با ابزار جمع‌آوری خود آن را بگیرید. سطح لاگ EF و HttpClient را بالا نبرید و بدنه، هدر و Query string را در پراکسی یا APM ثبت نکنید.

**هشدارها.** خطای `Request failed with 500`، `OTP delivery failed`، `Provider … did not confirm`، انقضای گواهی‌ها و این صف‌ها:

```sql
SELECT DispatchState, COUNT_BIG(*) AS Total, MIN(CreatedAt) AS OldestUtc
FROM dbo.Ops_OutboxEvent WHERE DispatchState IN ('Pending','Unknown') GROUP BY DispatchState;
SELECT SmsState, COUNT_BIG(*) AS Total, MIN(COALESCE(SmsUpdatedAt, CreatedAt)) AS OldestUtc
FROM dbo.Ntf_InAppNotification WHERE SmsState IS NOT NULL GROUP BY SmsState;
```

`Unknown` یعنی شاید ارسال شده باشد. آن را دستی به `Pending` برنگردانید. اول با کاوه‌نگار تطبیق دهید.

**بازگشت.**

1. ترافیک و برنامه را متوقف کنید.
2. پوشهٔ انتشار قبلی را برگردانید. هر نسخه را در پوشهٔ جدا نگه دارید.
3. نسخهٔ قبلی را فقط اگر با ساختار جدید پایگاه سازگار است اجرا کنید. ستون یا جدول را حذف نکنید و Migration معکوس اجرا نکنید، چون داده از بین می‌رود.
4. اگر داده باید برگردد، پایگاه، فایل و کلید را با هم از همان نقطه بازیابی کنید و پیش از بازگشایی، پرداخت‌ها، ممیزی و صف را تطبیق دهید.

**چند سرور.** اجرای هم‌زمان چند نمونه آزموده نشده است. با یک نمونه شروع کنید. سقف درخواست و سهمیهٔ نقشه برای هر فرایند جداست.

## ۱۰. کنترل پس از نصب

- [ ] `/health/live` برابر `Healthy` و `/health/ready` برابر `Healthy`، در نشانی عمومی و با TLS معمولی.
- [ ] HTTP به HTTPS هدایت می‌شود و Host ناشناخته ۴۰۰ یا ۴۰۴ می‌گیرد. در نصب زیر مسیر، نشانی بدون پیشوند ۴۰۴ می‌دهد.
- [ ] درخواست با هدر جعلی `X-Forwarded-Host` از بیرون اثری ندارد و پورت داخلی از بیرون بسته است.
- [ ] `/api/platform/providers` و `/api/cases` بدون ورود ۴۰۱ می‌دهند.
- [ ] مقدار تصادفی در CAPTCHA رد می‌شود و یک توکن دوبار پذیرفته نمی‌شود.
- [ ] کد پیامکی می‌رسد، یک‌بار مصرف است، پس از ۵ دقیقه و پس از ۵ خطا کار نمی‌کند، و در هیچ لاگی دیده نمی‌شود.
- [ ] مدیر نخست وارد می‌شود، اجرای دوم `bootstrap-first-admin` رد می‌شود و حساب دوم کارکنان ساخته و عضو می‌شود.
- [ ] ۲۰ کاربر در یک دقیقه از پشت پراکسی وارد می‌شوند (بند ۷-۶).
- [ ] پروندهٔ ساختگی از پیش‌نویس تا ثبت و ارزیابی پیش می‌رود. فایل PDF بارگذاری، اسکن و دانلود می‌شود و فایل آزمایشی EICAR رد می‌شود.
- [ ] کاربر کارگزاری دوم، پرونده و فایل کارگزاری اول را نمی‌بیند.
- [ ] پس از راه‌اندازی دوبارهٔ برنامه، نشست‌ها و فایل‌های قبلی باز می‌شوند (درستی `KeyRing`).
- [ ] اعلان درون‌برنامه‌ای پس از درخواست مدرک ساخته می‌شود و صف `Pending` خالی می‌شود.
- [ ] پشتیبان گرفته و در محیط جدا بازیابی شد و زمان آن ثبت شد.
- [ ] هش بستهٔ نصب‌شده و کامیت ثبت شد.

## ۱۱. وضعیت واقعی آزمون

این نتایج از اجرا **داخل بستهٔ استخراج‌شده** در یک پوشهٔ تازه، روی Windows 11 و LocalDB با سطح سازگاری ۱۵۰ به دست آمده است:

| مجموعه | پاس | شکست | رد |
|---|---:|---:|---:|
| Restore قفل‌شده، ساخت Release و انتشار | موفق، بدون خطا | ۰ | ۰ |
| Client | ۱۸۹ | ۰ | ۰ |
| Architecture | ۴۳ | ۰ | ۰ |
| Setup | ۴ | ۰ | ۰ |
| Integration بدون SQL، شامل کارگر PDF و ۱۰ آزمون Chrome با API شبیه‌سازی‌شده | ۷۱۲ | ۰ | ۰ |
| Integration با SQL، شامل دو سفر کامل Chrome | ۳۶۷ | ۵ | ۰ |
| **جمع آزمون‌های متمایز** | **۱۳۱۵** | **۵** | **۰** |

پنج شکست همگی در `SqlEnvironmentTests` هستند. این آزمون‌ها حساب محدود `IC_Developer` بدون نقش سرور را می‌خواهند و اجرا با حساب دیگری بوده است. تا اجرا با حساب محدود، این مورد تأییدنشده است. دو سفر مرورگر هم در ریشه و هم زیر `/insuranceclaims` پاس شدند.

کنترل ساختار هشت نمونهٔ گزارش (`scripts/Test-ReportSamples.ps1`) هم پاس شد. فایل‌های نمونه با دادهٔ ساختگی در `docs/samples/v1-f02` بسته‌اند و فقط برای همین کنترل آمده‌اند.

**بررسی ایمنی روی خروجی انتشار در حالت Production:** هر پنج کلید توسعه مانع شروع شدند. مقدار توسعهٔ CAPTCHA رد شد. فرمان‌های `migrate-database`، `create-staff-account`، `reset-staff-password` و `grant-member-administration` رد شدند. تنظیم ناقص سرویس، حلقهٔ کلید یا مسیر مانع شروع شد. **نبود رشتهٔ اتصال یا کلیدها مانع شروع نمی‌شود**، ولی ورود بسته می‌ماند و `/health/ready` آن را نشان می‌دهد.

**اجرا نشده:** آزمون کامل این نسخه با حساب محدود روی SQL Server 2019 در این سند ثبت نشده است. OTP، پیامک، CAPTCHA، ذخیره، اسکن و نقشهٔ واقعی، IIS، دامنه و گواهی واقعی، چند سرور، بار، آزمون نفوذ، پشتیبان و بازیابی هیچ‌کدام اجرا نشده‌اند.

### اجرای آزمون‌ها

```powershell
dotnet test --project tests/InsuranceClaims.Client.Tests -c Release
dotnet test --project tests/InsuranceClaims.Architecture.Tests -c Release
dotnet test --project tests/InsuranceClaims.Setup.Tests -c Release
npm --prefix tests/InsuranceClaims.Integration.Tests ci
$env:IC_TEST_CHROME = 'C:\Program Files\Google\Chrome\Application\chrome.exe'
foreach ($k in 'FE','FE04','FE05','FE06','FE07') { Set-Item "Env:IC_${k}_SCREENSHOTS" "$PWD\artifacts\shots\$k" }
$env:IC_BROWSER_TLS_PROBE = '1'
$env:IC_PDF_WORKER = "$PWD\artifacts\worker\PrivatePdf.exe"   # پس از انتشار کارگر PDF، بند ۷-۱۰
dotnet test --project tests/InsuranceClaims.Integration.Tests -c Release
```

هر متغیری که تنظیم نشود، فقط آزمون‌های وابسته به آن رد (Skip) می‌شوند. دو سفر کامل مرورگر با SQL با `IC_TEST_BROWSER=1` و `IC_TEST_BROWSER_ASSESSMENTS=1` فعال می‌شوند. مقدار `IC_TEST_BROWSER_MOUNT=/insuranceclaims` آن‌ها را زیر مسیر اجرا می‌کند.

بدون `IC_TEST_SQL` آزمون‌های SQL رد (Skip) می‌شوند. برای اجرای آن‌ها رشتهٔ اتصال یک پایگاه **یک‌بارمصرف** با نام دقیق `InsuranceClaims_Test`، Windows Authentication و TLS معتبر را در این متغیر بگذارید. **آزمون‌ها همهٔ جدول‌های آن پایگاه را پاک و دوباره می‌سازند.** پنج آزمون `SqlEnvironmentTests` انتظار دارند نام حساب `IC_Developer` و بدون نقش سرور باشد.

اسکریپت‌های `Test-V1Candidate.ps1`، `Test-V1F02Sql.ps1`، `Test-V1F03.ps1` و `Watch-SqlTests.ps1` به مخزن Git و دستگاه توسعه وابسته‌اند و از این بسته اجرا نمی‌شوند. `Setup-LocalSqlExpress.ps1`، `Invoke-DevSetup.ps1`، `Start-DevApp.ps1` و `Start-VisualReview.ps1` فقط برای دستگاه توسعه‌اند. هیچ‌کدام را روی سرور اجرا نکنید.
