# سند تحویل به تیم سرور ـ InsuranceClaims نسخهٔ ۱

تاریخ: ۲۰۲۶-۱۲-۲۶. این نسخه روی بستهٔ `7064145` ساخته شده است و دو چیز تازه دارد: صفحهٔ سادهٔ پرونده و مسیر خواندنی `GET /api/cases/{caseId}/assessment/status` (بند ۷-۱۳). **آخرین آزمون کامل با حساب محدود و SQL Server 2019 روی کامیت `f661102` بود و پاس شد. روی کد این نسخه، کامیت `2186c6f`، فقط آزمون‌های مرتبط با تغییر اجرا و همه پاس شدند. Staging اجرا نشده است** (بخش ۱۱). شناسهٔ کامیت در نام و توضیح (comment) فایل zip می‌آید.

**اگر بستهٔ `7064145` را نصب کرده‌اید، فقط دو ردیف اول تازه‌اند. اگر بستهٔ `dacf97a` را دارید، همهٔ ردیف‌ها:**

| موضوع | کار شما |
|---|---|
| صفحهٔ پرونده (تازه نسبت به بستهٔ `7064145`) | هیچ. کادر «قدم بعدی»، پنج تب به‌جای نُه تب و واژه‌های ساده‌تر. مجوزها و گردش کار همان است (بند ۷-۱۳) |
| وضعیت ارزیابی (تازه نسبت به بستهٔ `7064145`) | مسیر تازهٔ `GET /api/cases/{caseId}/assessment/status` را در پراکسی و WAF مانند بقیهٔ `/api/cases` باز بگذارید (بند ۷-۱۳) |
| پایگاه داده | هیچ. Migration، جدول، ستون یا مجوز تازه‌ای نیست و `schema.sql` همان است |
| تنظیم‌ها، رازها و سرویس‌های بیرونی | بخش تازهٔ `Providers:Kavenegar`، خاموش و خالی (بند ۴-۳). تا کد ارسال شما ثبت نشده، روشنش نکنید. بقیهٔ نام‌ها همان است |
| CAPTCHA | داخلی و روشن است و تنظیم یا سرویس نمی‌خواهد. مسیر تازهٔ `POST /api/auth/staff/captcha` را در پراکسی و WAF باز بگذارید. **با بیش از یک نمونه یا Worker Process، نشست چسبنده لازم است** (بند ۶-۵) |
| ارسال دوبارهٔ کد | مسیر تازهٔ `POST /api/auth/staff/resend` را در پراکسی و WAF مانند بقیهٔ `/api/auth` باز بگذارید و `Retry-After` را حذف نکنید (بند ۷-۸) |
| سهمیهٔ پیامک | تا سه پیامک برای هر کاربر در ده دقیقه (بند ۷-۸) |
| فهرست پرونده، تحویل و گزارش | فیلدهای تازه، فقط افزودنی (بند ۷-۹) |
| خودرو، پیوست و تاریخ (تازه نسبت به بستهٔ `003ab8e`) | تنظیمی لازم نیست. اگر برنامهٔ دیگری API را صدا می‌زند: `vehicleId` هر خودرو را در ویرایش پس بفرستد، حذف خودرویی که طرفی به آن وصل است `409 party_vehicle_missing` می‌گیرد، فهرست پیوست‌ها `offset`، `limit`، `nextOffset` و `total` دارد، و مرز روز در جست‌وجوی پرونده و بازهٔ گزارش‌ها ساعت ۰۰:۰۰ ایران (UTC+03:30) است. زمان‌های پاسخ همچنان UTC هستند |
| نشانی ناشناخته در مرورگر | به‌جای پاسخ خام ۴۰۱، صفحهٔ «یافت نشد» با کد ۴۰۴. مسیرهای `/api`، `/health` و فایل‌ها همان پاسخ قبلی را می‌دهند. اگر پراکسی برای ۴۰۴ صفحهٔ خودش را می‌گذارد، آن را برای این برنامه خاموش کنید |
| رابط کاربری | رنگ پیش‌فرض سرمه‌ای و سبزآبی و حالت تاریک. رنگ منتشرشدهٔ کارگزاری‌ها تغییر نمی‌کند. CSP همان است و فایل بیرونی تازه‌ای ندارد |
| مرورگر کاربران | Chrome یا Edge نسخهٔ ۱۲۳، Safari نسخهٔ ۱۸ یا Firefox نسخهٔ ۱۲۸ به بالا |
| بازگشت | بستهٔ قبلی با همین پایگاه کار می‌کند (بخش ۹) |

این سند همراه سورس تحویل می‌شود و برای نصب کافی است. هر نشانی فایل نسبت به ریشهٔ همین بسته است. اگر در توضیحات کد به پوشهٔ `docs` یا شناسه‌هایی مثل `ADR-…` اشاره شده، به آن‌ها نیاز ندارید.

## ۱. وضعیت در یک نگاه

**برنامه ساخته، منتشر و با پایگاه داده اجرا می‌شود، اما هنوز آمادهٔ بهره‌برداری نیست.** **تا پیامک واقعی وصل نشود، هیچ مدیر یا کارمندی، از جمله حساب‌های تازه، نمی‌تواند وارد شود:**

| # | مانع | نتیجهٔ فعلی در Production | بخش |
|---|---|---|---|
| ۱ | ارسال واقعی کد یک‌بارمصرف (OTP) | ورود با ۵۰۳ رد می‌شود. ساخت مدیر نخست، مدیر سراسری و حساب کارکنان هم ممکن نیست | ۷-۱ |
| ۲ | ذخیرهٔ خصوصی فایل، اسکن بدافزار و حلقهٔ کلید | بارگذاری فایل رد می‌شود | ۷-۷ |
| ۳ | ۱۹ مرجع تأیید بیمه‌ای، مالی و هویتی | ارجاع به بیمه‌گر، مبلغ، پرداخت، خاتمه و ثبت شخصی بسته‌اند | ۷-۱۱ |
| ۴ | شواهد پذیرش روی سرور مقصد | انتشار مجاز نیست | ۷-۱۲ |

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

### ۳-۱. اجرا با Visual Studio، فقط برای توسعه

`InsuranceClaims.Host` با F5 در محیط Development بالا می‌آید. پروفایل آن در `src/Web/InsuranceClaims.Host/Properties/launchSettings.json` است و روی سرور و در خروجی انتشار اثری ندارد.

1. Visual Studio 2026 با Workload «ASP.NET and web development» و SDK بخش ۲. نسخهٔ 2022 این SDK را نمی‌شناسد.
2. `InsuranceClaims.slnx` را باز کنید، روی `InsuranceClaims.Host` راست‌کلیک و **Set as Startup Project** را بزنید. این کار یک بار لازم است.
3. F5 را بزنید و اگر پرسید، گواهی توسعهٔ HTTPS را بپذیرید. مرورگر `https://localhost:7443/sign-in` را باز می‌کند. ورود فقط با HTTPS کار می‌کند.

بدون هیچ تنظیمی صفحهٔ ورود و پرسش امنیتی دیده می‌شوند. برای ورود کامل، روی همان پروژه **Manage User Secrets** را بزنید و این‌ها را بگذارید. کلیدها را با دستور بند ۴-۱ بسازید و از کلید سرور استفاده نکنید:

```json
{
  "ConnectionStrings:InsuranceClaims": "<پایگاه توسعهٔ جدا، نه پایگاه سرور>",
  "Authentication:OtpKey": "<کلید تصادفی>",
  "Identity:PhoneProtectionKey": "<کلید تصادفی دیگر>",
  "Authentication:UseDevConsoleOtp": "true",
  "Files:UseDevLocalStore": "true",
  "Files:UseDevScanner": "true"
}
```

سپس در پوشهٔ `src/Web/InsuranceClaims.Host`، پس از یک بار ساخت، پایگاه و مدیر نخست را بسازید:

```powershell
dotnet bin/Debug/net10.0/InsuranceClaims.Host.dll migrate-database --environment Development
dotnet bin/Debug/net10.0/InsuranceClaims.Host.dll bootstrap-first-admin --environment Development
```

کد ورود پیامک نمی‌شود و در پنجرهٔ کنسول برنامه دیده می‌شود. کلیدهای `UseDev…` فقط در Development پذیرفته‌اند (بند ۴-۵).

## ۴. تنظیمات و رازها

جداکنندهٔ متغیر محیطی دو زیرخط است: `Authentication:OtpKey` می‌شود `Authentication__OtpKey`. مقدار هیچ رازی در بسته نیست و نباید در `appsettings.json`، `web.config` داخل Git، خط فرمان یا لاگ نوشته شود. رازها را از مخزن راز سازمان به حساب سرویس تزریق کنید (در IIS: متغیرهای محیطی Application Pool). تنها جایگزین مجاز، فایل `appsettings.Production.json` روی خود سرور است (بند ۴-۳).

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
| `TenantRouting__TrustedProxies__0`، `__1` و … | IP دقیق هر پراکسی. بازه (CIDR) پذیرفته نیست و جلوی شروع را می‌گیرد. این مورد و `ProxyHost` فقط با هم معتبرند. `X-Forwarded-For` فقط از همین نشانی‌ها پذیرفته می‌شود (بند ۶-۲) |
| `ForwardedHeaders_Enabled` | تنظیم نکنید. `true` مانع شروع برنامه می‌شود |
| `Outbox__DispatchEnabled` | `true` برای اعلان درون‌برنامه‌ای و پیامک کاری. بدون آن هیچ اعلانی ساخته نمی‌شود |

### ۴-۳. سرویس‌های بیرونی

برای هر یک از `Otp`، `Captcha`، `Sms`، `Storage`، `Scanner` و `Reports` (`Captcha` فقط اگر به‌جای CAPTCHA داخلی، سرویس بیرونی می‌خواهید، بند ۷-۳):

| نام | راز؟ | قاعده |
|---|---|---|
| `Providers__X__Enabled` | خیر | `true` فقط پس از آماده‌بودن سرویس |
| `Providers__X__Origin` | خیر | مانند `https://otp.example.ir`، فقط HTTPS، نام DNS، پورت ۴۴۳، بدون مسیر |
| `Providers__X__Token` | بله | ۳۲ تا ۵۱۲ نویسه از حروف و ارقام لاتین و `-` `_` `.`، برای هر سرویس متفاوت |
| `Providers__X__ApprovalId` | خیر | UUID غیرصفر مرجع تأیید داخلی |

| تنظیم تکمیلی | توضیح |
|---|---|
| `Providers__Captcha__FrameOrigin` | فقط برای CAPTCHA بیرونی: مبدأ HTTPS صفحهٔ آن، جدا از دامنهٔ برنامه و نقشه |
| `Neshan__Enabled`، `Neshan__ApprovalId`، `Neshan__FrameOrigin`، `Neshan__RequestsPerDay` | نقشهٔ نشان. سقف روزانه برای هر فرایند است |
| `Neshan__SearchApiKey`، `Neshan__ReverseApiKey` | راز. کلیدهای سمت سرور نشان |
| `Reports__Excel__ApprovalId`، `Reports__Pdf__ApprovalId`، `Reports__Counts__ApprovalId` | مجوز جدا برای هر خروجی |
| `Reports__Pdf__Worker`، `Reports__Pdf__Sha256` | مسیر مطلق `PrivatePdf.exe` و هش SHA-256 آن با حروف بزرگ |

سرویسی که `Enabled=true` باشد ولی تنظیم ناقص داشته باشد، عمداً جلوی شروع برنامه را می‌گیرد.

**کاوه‌نگار.** جای تنظیم‌ها در `src/Web/InsuranceClaims.Host/appsettings.json` آماده و خالی است و به کلاس `KavenegarOptions` وصل می‌شود (`src/Web/InsuranceClaims.Host/Providers/Kavenegar.cs:26`):

| نام | راز؟ | قاعده |
|---|---|---|
| `Providers__Kavenegar__Enabled` | خیر | `true` فقط پس از ثبت کد ارسال (بند ۷-۱) |
| `Providers__Kavenegar__ApiKey` | **بله** | کلید حساب. فقط حروف و ارقام لاتین، `-` و `_` |
| `Providers__Kavenegar__OtpTemplate` | خیر | نام الگوی تأییدشدهٔ کد ورود |
| `Providers__Kavenegar__SenderLine` | خیر | خط فرستندهٔ پیامک کاری. فقط اگر `ISmsGateway` هم ثبت شود الزامی است |
| `Providers__Kavenegar__TimeoutSeconds` | خیر | ۱ تا ۳۰ ثانیه. خالی یعنی ۵ |

کلید واقعی را به یکی از این دو راه بدهید و در `appsettings.json` ننویسید:

1. **متغیر محیطی (پیشنهاد ما).** `Providers__Kavenegar__ApiKey` را در متغیرهای محیطی Application Pool بگذارید. اگر هر دو راه پر باشند، متغیر محیطی برنده است.
2. **فایل `appsettings.Production.json`** کنار `InsuranceClaims.Host.dll` روی سرور:

```json
{ "Providers": { "Kavenegar": {
  "Enabled": true, "ApiKey": "<کلید>", "OtpTemplate": "<نام الگو>", "SenderLine": "<خط>" } } }
```

   - این نام در `.gitignore` مخزن هست. فایل را فقط روی سرور بسازید، نه در پوشهٔ سورس، چون `dotnet publish` آن را داخل خروجی کپی می‌کند.
   - دسترسی خواندن را فقط به حساب سرویس و اجراکنندهٔ فرمان‌های بند ۵-۴ بدهید.
   - فقط وقتی خوانده می‌شود که محیط `Production` باشد. فرمان‌های بند ۵-۴ را از داخل پوشهٔ نصب اجرا کنید تا همین فایل را ببینند.
   - اگر هر نسخه را در پوشهٔ جدا نصب می‌کنید، فایل را به پوشهٔ تازه هم ببرید.

پس از هر تغییر، برنامه را دوباره راه‌اندازی کنید.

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
- نتیجهٔ درست: ۷۸ جدول که ده تای آن‌ها جدول تاریخچه‌اند، به نام `{Iam,Org,Cfg,Case,Asm,Doc,Clm,Aud,Ops,Ntf}_MigrationsHistory`. اسکریپت هیچ دادهٔ نمونه یا حسابی نمی‌سازد.
- اجرای دوبارهٔ همان فایل بی‌خطر است. هر دو اجرا روی پایگاه تازه در LocalDB (سطح ۱۵۰) موفق بود. روی SQL Server 2019 شما اجرا نشده است.
- **این نسخه Migration تازه ندارد.** آخرین Migration همان `20261224090000_AddTemporaryStaffPassword` است که در بستهٔ `dacf97a` هم بود. ستون اختیاری `TemporaryPasswordExpiresAt` و یک قید UTC را به `dbo.Iam_StaffCredential` اضافه می‌کند. جدول تازه یا تغییر داده ندارد و داخل همان `schema.sql` است. **اول اسکریپت پایگاه و بعد برنامهٔ تازه را نصب کنید**، چون برنامه بدون آن ستون ورود کارکنان را انجام نمی‌دهد.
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

### ۵-۴. فرمان‌های مدیریتی و مدیر سراسری

| فرمان | کار | تکرار |
|---|---|---|
| `bootstrap-first-admin` | نخستین کارگزاری و مدیر آن (بند ۵-۳) | فقط یک بار |
| `bootstrap-platform-admin` | نخستین مدیر سراسری پلتفرم | فقط یک بار |
| `create-staff-account` | حساب بدون عضویت، برای مدیر اولیهٔ کارگزاری‌های بعدی. مدیر سراسری سپس آن را تعیین می‌کند | هر بار یک حساب |
| `reset-staff-password` | رمز تازه برای کسی که مدیر بالادست ندارد، مثل مدیر کارگزاری | مجاز |
| `manage-tenant-domain` | ثبت و فعال‌سازی دامنه (بند ۶-۲) | مجاز |

شرط‌های مشترک `bootstrap-platform-admin`، `create-staff-account` و `reset-staff-password` در Production:

- اجراکننده عضو گروه محلی ویندوز `InsuranceClaims Deployment Administrators` باشد و ترمینال تعاملی باز کند. گروه را مدیر سرور می‌سازد. پس از عضویت باید دوباره وارد ویندوز شود. شناسهٔ ویندوز (SID) او در ممیزی ثبت می‌شود.
- متغیرهای محیطی همان برنامه (رشتهٔ اتصال، `Authentication__OtpKey`، `Identity__PhoneProtectionKey` و سرویس OTP) در همان نشست تنظیم باشند. `Identity__PhoneProtectionKey` باید **دقیقاً همان کلید برنامه** باشد.
- اتصال با Windows Authentication با حساب **اجراکننده** برقرار می‌شود، نه حساب سرویس. DBA باید او را عضو نقش `ic_app` کند (بند ۵-۲).
- سرویس OTP وصل باشد. هر سه فرمان کد را به موبایل می‌فرستند و بدون آن رد می‌شوند.
- رمز فقط پنهان پرسیده می‌شود، روی خط فرمان پذیرفته نیست و در خروجی، لاگ یا ممیزی نوشته نمی‌شود.

**مدیر سراسری:**

```powershell
dotnet InsuranceClaims.Host.dll bootstrap-platform-admin
```

فرمان نام پایگاه را تأیید می‌گیرد و سپس سه شناسهٔ مرجع، شناسهٔ ورود، رمز (۱۲ تا ۱۲۸ نویسه، دو بار)، موبایل و کد پیامکی را می‌پرسد. حساب، نقش `PlatformSuperAdmin` و ممیزی در یک تراکنش ثبت می‌شوند. ورود او در `/sign-in?platform=true` همیشه رمز و کد می‌خواهد. این حساب باید از حساب مدیر کارگزاری جدا باشد. اجرای دوباره رد می‌شود و چیزی را تغییر نمی‌دهد، حتی اگر نقش قبلی لغو شده باشد.

| شناسهٔ مرجع (UUID) | به چه سندی اشاره می‌کند | چه کسی می‌دهد |
|---|---|---|
| Authority decision | تصمیم دربارهٔ اینکه چه کسی مدیر سراسری باشد | مالک محصول |
| Owner approval | تأیید کتبی مالک پلتفرم | مالک محصول |
| Identity evidence | مدرک بررسی هویت همان شخص | مسئول احراز هویت که مالک محصول تعیین می‌کند |

این سه شناسه **پیش از اجرای فرمان و پس از ثبت سندها** در سامانهٔ ثبت تصمیم یا پروندهٔ مالک محصول ساخته می‌شوند و اجراکننده همان لحظه وارد می‌کند. در این بسته هیچ مقداری نیست. تا مالک محصول آن‌ها را نداده، فرمان را اجرا نکنید و مقدار ساختگی وارد نکنید. برنامه فقط شکل UUID را بررسی می‌کند و درستی سند را نمی‌سنجد.

`reset-staff-password` برای مدیر سراسری، افزون بر کد پیامکی، شناسهٔ تأیید مالک پلتفرم را هم می‌خواهد و در ممیزی ثبت می‌کند. اگر موبایل تأییدشدهٔ حساب از دست رفته باشد، هیچ فرمانی آن را عوض نمی‌کند.

### ۵-۵. حساب کارکنان

مدیر کارگزاری یا بیمه‌گر در صفحهٔ «اعضا» و فقط در سازمان خودش این کارها را انجام می‌دهد:

| کار | رفتار |
|---|---|
| ساخت حساب تازه | نام کاربری، موبایل خود عضو و نقش. برنامه یک رمز موقت تصادفی را **فقط یک بار** نشان می‌دهد |
| بازنشانی رمز | با کد تازهٔ خود مدیر. رمز موقت تازه می‌سازد و همهٔ نشست‌های عضو را می‌بندد. موبایل عوض نمی‌شود |
| غیرفعال کردن | نقش‌ها و نشست‌ها فوراً پایان می‌یابند. **بازگشت به همان سازمان ممکن نیست** |

**ورود حساب تازه، پس از اتصال پیامک:**

1. عضو در `/sign-in` نام کاربری، رمز موقت و پاسخ پرسش امنیتی را وارد می‌کند.
2. کد به موبایلی می‌رود که مدیر ثبت کرده است.
3. عضو کد و رمز تازهٔ خود را وارد می‌کند. موبایل در همین لحظه تأیید می‌شود.
4. دوباره با رمز تازه وارد می‌شود. نقش‌های دارای اختیار حساس، کد پیامکی هم لازم دارند.

رمز موقت هیچ‌وقت نشست نمی‌سازد و پس از ۲۴ ساعت از کار می‌افتد. در آن صورت مدیر رمز را بازنشانی می‌کند.

بازنشانی از این صفحه برای خود مدیر، مدیر دیگر، مدیر سراسری و حسابی که در سازمان دیگری هم عضو است رد می‌شود. برای این‌ها از `reset-staff-password` استفاده کنید.

محدودیت‌های شناخته‌شده:

- مدیر می‌تواند با موبایل شخص دیگری حساب «کارگزار» بسازد. برنامه فقط موبایل خود مدیر را رد می‌کند. رخدادهای `Member.CreateAccount` را دوره‌ای بازبینی کنید.
- اگر عضوی با همان موبایل قبلاً از ورود شخصی استفاده کرده باشد، پس از تأیید موبایل کارکنان، ورود شخصی او بسته می‌شود و بررسی انسانی لازم دارد.

## ۶. میزبانی

### ۶-۱. IIS

- Hosting Bundle را نصب کنید. Application Pool با `No Managed Code` و حساب سرویس اختصاصی.
- `Start Mode = AlwaysRunning` و `Idle Time-out = 0`. وگرنه کارگرهای اعلان و پیامک با خواب برنامه متوقف می‌شوند.
- `Maximum Worker Processes = 1` (مقدار پیش‌فرض). بیشتر از یک، بدون نشست چسبنده ورودها را رد می‌کند (بند ۶-۵).
- حساب سرویس روی پوشهٔ برنامه فقط حق خواندن و اجرا داشته باشد.
- هر انتشار `web.config` را بازنویسی می‌کند. تنظیم‌ها را در Application Pool نگه دارید.
- برنامه به‌تنهایی Windows Service نیست. برای اجرای Kestrel بدون IIS باید ابزار مدیریت سرویس خودتان را به کار ببرید.

### ۶-۲. دامنه و TLS

برنامه Host هر درخواست را بررسی می‌کند. Host ناشناخته رد می‌شود. سه حالت:

1. **دامنهٔ مشترک.** نام دقیق در `TenantRouting__SharedHosts`. کارگزاری‌ها از `/b/{key}/sign-in` وارد می‌شوند.
2. **پشت پراکسی.** پراکسی هدرهای `Forwarded`، `X-Forwarded-*` و `X-Original-*` کاربر را حذف کند، Host داخلی را برابر `ProxyHost` بفرستد و دقیقاً یک `X-Forwarded-Host` (دامنهٔ عمومی)، یک `X-Forwarded-Proto: https` و `X-Forwarded-For` با IP واقعی کاربر بسازد. پورت داخلی فقط از پراکسی در دسترس باشد.
   - سقف ورود (ده درخواست در دقیقه) برای هر IP واقعی کاربر جدا حساب می‌شود. برای IPv6 هر شبکهٔ `/64` یک کاربر است.
   - `X-Forwarded-For` فقط وقتی خوانده می‌شود که اتصال از `TrustedProxies` باشد. برنامه از سمت راست می‌خواند، از نشانی پراکسی‌های مورد اعتماد می‌گذرد و اولین نشانی بعدی را کاربر می‌داند. پس مقدار جعلی کاربر که سمت چپ می‌ماند اثری ندارد. IP همراه با پورت هم پذیرفته است.
   - اگر دو پراکسی پشت سر هم دارید، IP هر دو را ثبت کنید. در غیر این صورت سقف برای پراکسی بیرونی مشترک می‌شود.
   - هدر نامعتبر با ۴۰۰ رد می‌شود. **اگر پراکسی این هدر را نفرستد، همهٔ کاربران یک سقف مشترک دارند.** بدون تنظیم پراکسی، هدر نادیده گرفته می‌شود.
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

### ۶-۵. بیش از یک نمونه یا Worker Process: نشست چسبنده لازم است

**اگر برنامه در بیش از یک نمونه یا بیش از یک Worker Process در IIS اجرا شود، نشست چسبنده (Sticky Session یا Session Affinity) الزامی است.** همهٔ درخواست‌های یک مرورگر باید به همان فرایند برسند. پرسش امنیتی ورود فقط در حافظهٔ فرایندی است که آن را ساخته و نمونهٔ دیگر پاسخ درست را هم با `400 captcha_rejected` رد می‌کند.

| چیدمان | کار شما |
|---|---|
| یک نمونه با یک Worker Process (پیشنهاد ما) | هیچ |
| چند سرور پشت متعادل‌کننده | نشست چسبنده با کوکیِ خود متعادل‌کننده، برای کل برنامه. چسبندگی با IP کافی نیست، چون IP کاربر موبایل عوض می‌شود |
| چند Worker Process در یک Application Pool (Web Garden) | به کار نبرید. IIS درخواست یک کاربر را به فرایند ثابتی نمی‌فرستد. اگر چند فرایند لازم است، چند سایت جدا بسازید و پشت متعادل‌کننده با نشست چسبنده بگذارید |

در چند نمونه، پوشهٔ `KeyRing` و گواهی آن هم باید مشترک باشد، وگرنه کوکی‌ها در نمونهٔ دیگر خوانده نمی‌شوند. سقف درخواست‌ها برای هر نمونه جدا شمرده می‌شود (بند ۷-۳). اجرای چند نمونه آزموده نشده است.

## ۷. کارهای باقی‌مانده

### ۷-۱. OTP واقعی با کاوه‌نگار ـ مانع

کد ارسال را شما می‌نویسید. ساخت کد، انقضا، شمارش خطا و مصرف یک‌بار، تنظیم‌ها و محل اتصال آماده است. مسیر فایل‌های `Kavenegar.cs` و `ProviderSetup.cs` پوشهٔ `src/Web/InsuranceClaims.Host/Providers/` است.

| موضوع | جزئیات |
|---|---|
| **تنها محل ثبت** | متد `KavenegarSenders.Register` در `Kavenegar.cs:13`، زیر توضیح `SERVER TEAM` در خط ۱۵ |
| رابط | `IOtpTransport` در `src/Modules/InsuranceClaims.Modules.Iam/Contracts/AuthenticationProviders.cs:39` |
| امضا | `Task SubmitAsync(string destination, string code, DateTimeOffset expires, CancellationToken token)` |
| محل کلاس جدید | یک فایل تازه در همان پوشهٔ `Providers` |
| تنظیم‌ها | `IOptions<KavenegarOptions>` را در سازنده بگیرید. مهلت آماده در `options.Timeout` است |
| اتصال به ورود | خودکار، در `src/Modules/InsuranceClaims.Modules.Iam/IamModule.cs:74`. فایل دیگری را تغییر ندهید |
| ورودی | `destination` به شکل `+989…`، کد شش رقمی با اعتبار پنج دقیقه |
| موفق | برگشت عادی، فقط پس از تأیید کاوه‌نگار |

**تا پیش از ثبت و تنظیم، Production بسته می‌ماند:**

| حالت | رفتار |
|---|---|
| `Enabled=false` (پیش‌فرض) | هیچ کدی فرستاده نمی‌شود، ورود ۵۰۳ می‌دهد و `/health/ready` برابر `Degraded` است |
| `Enabled=true` بدون کد ارسال، با تنظیم ناقص یا هم‌زمان با `Providers__Otp__Enabled=true` | برنامه و فرمان‌های مدیریتی شروع نمی‌شوند. پیام خطا علت را می‌گوید، بدون مقدار تنظیم |
| روشن‌بودن کد توسعه خارج از Development | برنامه شروع نمی‌شود (بند ۴-۵). هیچ‌وقت کد توسعه جای پیامک را نمی‌گیرد |

**کد شما باید:**

- کد، کلید و شمارهٔ کامل موبایل را در هیچ لاگ، خطا، Trace یا فایلی ننویسد. برای لاگ، فقط نوع خطا کافی است.
- چون کلید کاوه‌نگار **داخل نشانی** است، نشانی را هم راز بداند: `.RemoveAllLoggers()` روی HttpClient، بدون Redirect و Cookie، و `ActivityHeadersPropagator = null`. نشانی خروجی را در پراکسی و APM هم ثبت نکنید.
- هر شکست را `InvalidOperationException` با متن ثابت کند تا کد باطل و پاسخ ۵۰۳ شود. **پایان مهلت HttpClient را هم تبدیل کند.** آن خطا از نوع `OperationCanceledException` است و برنامه آن را لغو از سوی کاربر می‌داند، پس اگر تبدیل نشود کد باطل نمی‌شود.
- دوباره نفرستد. شمارش برنامه ارسال خودکار را نمی‌بیند (بند ۷-۸).
- کد را پس از ارسال نگه ندارد.

ثبت پیشنهادی در `KavenegarSenders.Register`:

```csharp
services.AddHttpClient("kavenegar", client => client.Timeout = options.Timeout)
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
        { AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ActivityHeadersPropagator = null })
    .RemoveAllLoggers();
services.AddSingleton<IOtpTransport, KavenegarOtpTransport>();
```

اگر سرور فقط از راه پراکسی به اینترنت می‌رسد، `UseProxy = false` را بردارید.

نمونهٔ کلاس برای شروع، با متد `verify/lookup` و الگوی دارای `%token`. در برنامه نیست، با کد فعلی کامپایل شد و به کاوه‌نگار وصل نشده است:

```csharp
internal sealed class KavenegarOtpTransport(IHttpClientFactory clients, IOptions<KavenegarOptions> settings) : IOtpTransport
{
    public async Task SubmitAsync(string destination, string code, DateTimeOffset expires, CancellationToken token)
    {
        KavenegarOptions options = settings.Value;
        string receptor = destination.StartsWith("+98", StringComparison.Ordinal)
            ? "0" + destination[3..] : "00" + destination[1..];
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            { ["receptor"] = receptor, ["token"] = code, ["template"] = options.OtpTemplate });
        using HttpClient client = clients.CreateClient("kavenegar");
        try
        {
            using HttpResponseMessage response = await client.PostAsync(
                $"https://api.kavenegar.com/v1/{options.ApiKey}/verify/lookup.json", form, token);
            using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
            if (response.IsSuccessStatusCode
                && body.RootElement.GetProperty("return").GetProperty("status").GetInt32() == 200) return;
        }
        catch (Exception) when (!token.IsCancellationRequested) { }
        throw new InvalidOperationException("OTP submission not confirmed.");
    }
}
```

**آزمون.** کنار `tests/InsuranceClaims.Integration.Tests/KavenegarSetupTests.cs` این‌ها را اضافه کنید: موفق، خطای کاوه‌نگار، قطع، پایان مهلت، و نبود کد، کلید و شماره در لاگ. آزمون `EnabledBeforeTheSendersExist_StopsTheStartup` پس از ثبت کد شما عمداً شکست می‌خورد. همان موقع حذفش کنید.

**راه دیگر، درگاه میانی.** سرویسی بسازید که `POST {Origin}/v1/otp` را با `Authorization: Bearer`، هدر `Idempotency-Key` و بدنهٔ `{destination, code, expires}` بگیرد و `200` با `{"status":"accepted"}` یا `"delivered"` برگرداند. در این حالت فقط `Providers__Otp__*` لازم است، کد تغییر نمی‌کند و کاوه‌نگار خاموش می‌ماند.

### ۷-۲. پیامک کاری و فهرست همهٔ پیامک‌ها

| موضوع | جزئیات |
|---|---|
| رابط | `ISmsGateway` در `src/Modules/InsuranceClaims.Modules.Ntf/Contracts/Notifications.cs:8`: `bool IsConfigured` و `Task SendAsync(SmsMessage message, CancellationToken cancellationToken)` |
| ثبت | همان `KavenegarSenders.Register` در `Kavenegar.cs:13`. اختیاری است. بدون آن فقط کد ورود فرستاده می‌شود. با `Providers__Sms__Enabled=true` هم‌زمان پذیرفته نیست |
| فعال‌شدن | `Outbox__DispatchEnabled=true`، و مدیر سراسری ویژگی `SmsNotifications` را برای کارگزاری روشن کند. اعلام آمادگی ویژگی خودکار است |
| نمونهٔ موجود | `BusinessSms` در `src/Web/InsuranceClaims.Host/Providers/Authentication.cs`. مانند آن، پیام بدون `DeliveryId` یا با متنی جز `SmsMessage.GenericNotice` را رد کنید |
| ورودی | موبایل `09…` و متن ثابت `SmsMessage.GenericNotice`. هیچ اطلاعات پرونده‌ای در پیامک نیست. متن را تغییر ندهید |
| خروجی | `message.Receipt` باید `Accepted`، `Delivered` یا `Failed` شود. اگر نتیجه معلوم نیست، استثنا بدهید تا `Unknown` بماند |
| جلوگیری از تکرار | `DeliveryId` یک UUID است ولی `localid` کاوه‌نگار عدد ۶۴ بیتی است. نگاشت ثابت و یکتا بسازید و برای پیگیری `Unknown` از `sms/statuslocalmessageid` استفاده کنید |

قاعده‌های لاگ، نشانی و نفرستادن دوباره در بند ۷-۱ اینجا هم برقرار است. وضعیت `Accepted` خودکار به `Delivered` تبدیل نمی‌شود، چون پیگیری یا Webhook نوشته نشده است.

**همهٔ پیامک‌هایی که برنامه می‌فرستد:**

| نوع | چه زمانی | گیرنده | رابط |
|---|---|---|---|
| کد ورود کارکنان | پس از رمز درست، برای نقش‌هایی که کد لازم دارند | موبایل تأییدشدهٔ عضو | `IOtpTransport` |
| کد ورود مدیر سراسری | هر ورود | موبایل تأییدشدهٔ او | `IOtpTransport` |
| کد تعویض رمز موقت | نخستین ورود یا پس از بازنشانی رمز | موبایل ثبت‌شدهٔ عضو | `IOtpTransport` |
| کد تأیید عملیات حساس | مثل خاتمهٔ پرونده، ثبت پرداخت، بازنشانی رمز عضو یا تعلیق سازمان | انجام‌دهندهٔ عملیات | `IOtpTransport` |
| کد ورود شخصی | ورود بیمه‌گذار و طرف حادثه | شمارهٔ واردشده | `IOtpTransport` |
| کد فرمان‌های سرور | `bootstrap-first-admin`، `bootstrap-platform-admin`، `create-staff-account` و `reset-staff-password` | موبایل صاحب حساب | `IOtpTransport` |
| اعلان درخواست مدرک | ثبت درخواست مدرک | شخص مخاطب درخواست | `ISmsGateway` |
| اعلان خاتمهٔ پرونده | بسته‌شدن پرونده | اشخاص دارای دسترسی به پرونده | `ISmsGateway` |
| اعلان پرداخت | ثبت، گزارش، توقف، اصلاح یا ابطال پرداخت | کارکنان دارای مجوز دیدن مالی | `ISmsGateway` |

- ارسال دوبارهٔ کد (بند ۷-۸) همان نوع کد است. رابط، نوع کد را به شما نمی‌گوید، پس **یک الگو برای همهٔ کدها** بسازید، با متنی که هم برای ورود و هم برای تأیید عملیات درست باشد.
- هر سه نوع اعلان همان یک متن ثابت را دارند و فقط به موبایل تأییدشده می‌روند.
- بقیهٔ رخدادها، مثل ثبت پرونده، تخصیص ارزیاب یا بررسی مدرک، فقط اعلان درون‌برنامه‌ای دارند.

### ۷-۳. CAPTCHA داخلی ـ انجام شد

کاری از شما نمی‌خواهد، جز باز گذاشتن مسیر و رعایت حد چند نمونه. تنظیم، کلید، سرویس بیرونی و Migration ندارد و در Production از ابتدا روشن است.

| موضوع | رفتار |
|---|---|
| پرسش | «حاصل جمع ۷ و ۵ چند است؟» با دو عدد تصادفی ۱ تا ۹. پاسخ با رقم فارسی، عربی یا لاتین پذیرفته است |
| کجا | ورود کارکنان و مدیر سراسری، و پیش از کد تأیید عملیات حساس. ورود شخصی مانند قبل CAPTCHA ندارد |
| مسیر | `POST /api/auth/staff/captcha` با CSRF و بدنهٔ `{"action":"signin"}` یا `"fresh"` |
| پاسخ | `challengeId` تصادفی، `question` و `expiresAt`. پاسخ درست، هش یا کوکی فرستاده نمی‌شود |
| ارسال | `captchaResponse` برابر `challengeId`، یک نقطه و آنچه کاربر نوشته است |
| مصرف | هر پرسش یک بار، حتی با پاسخ نادرست یا دو درخواست هم‌زمان. عمر پنج دقیقه. پس از هر خطا و پس از انتخاب سازمان، پرسش تازه می‌آید |
| سقف ساخت | ۳۰ پرسش در دقیقه برای هر IP، جدا از سقف ده درخواست ورود. پس از آن `429 rate_limited` |
| سقف‌های قبلی | ده درخواست در دقیقه، پنج خطا و قفل ۱۵ دقیقه‌ای تغییر نکرده‌اند |

**این فقط حفاظت پایه در برابر ربات است.** جلوی ربات‌های عمومی را می‌گیرد، نه برنامه‌ای که برای همین سامانه نوشته شود، چون متن پرسش خواندنی است تا صفحه‌خوان هم آن را بخواند. حفاظت اصلی همان سقف‌ها، قفل حساب و کد پیامکی است. سقف درخواست در پراکسی یا WAF را هم توصیه می‌کنیم.

**حد چند نمونه.** پرسش‌های باز فقط در حافظهٔ همان فرایند هستند:

- با چند سرور یا چند Worker Process، پاسخی که به نمونهٔ دیگری برسد رد می‌شود (`400 captcha_rejected`). یک نمونه اجرا کنید یا نشست چسبنده بگذارید (بند ۶-۵).
- سقف‌ها هم برای هر نمونه جدا شمرده می‌شوند، پس با دو نمونه عملاً دو برابرند. قفل حساب در پایگاه است و مشترک می‌ماند.
- پس از راه‌اندازی دوباره یا Recycle، کاربری که فرم را باز دارد یک بار رد می‌شود و پرسش تازه می‌گیرد.
- هر نمونه حداکثر ۲۰٬۰۰۰ پرسش نگه می‌دارد. با پرشدن، قدیمی‌ترین کنار می‌رود.

**کد.** `SumCaptcha` در `src/Modules/InsuranceClaims.Modules.Iam/Authentication/SumCaptcha.cs`، پشت رابط `ICaptchaVerifier`. جانشین توسعه (`Authentication__UseDevTestCaptcha`) همچنان فقط در Development کار می‌کند و بیرون از آن جلوی شروع را می‌گیرد.

**سرویس بیرونی، اختیاری.** اگر حفاظت قوی‌تری خواستید، با `Providers__Captcha__*` جای نسخهٔ داخلی را می‌گیرد و کد تغییر نمی‌کند:

| موضوع | جزئیات |
|---|---|
| پیاده‌سازی موجود | `Captcha` در `src/Web/InsuranceClaims.Host/Providers/Authentication.cs`، درگاه `POST {Origin}/v1/captcha/consume` |
| درخواست درگاه | `{response, action, host}` با `action` برابر `signin` یا `fresh` |
| پاسخ درگاه | `{"status":"consumed","action":…,"host":…,"issuedAt":…}`. `host` و `action` دقیق و زمان صدور در پنج دقیقهٔ اخیر |
| سمت مرورگر | صفحه‌ای در ریشهٔ `FrameOrigin` که با `#signin` یا `#fresh` باز می‌شود و با `postMessage` به مبدأ دقیق برنامه، `{action,type:"ready"}`، سپس `{action,type:"proof",token}` یا `{action,type:"error"}` می‌فرستد. کد گیرنده: `src/Web/InsuranceClaims.Host/wwwroot/provider-frames.js` |

درگاه باید هر توکن را فقط یک بار بپذیرد، حتی با دو درخواست هم‌زمان. مقدار توسعهٔ CAPTCHA در این کلاس صریحاً رد می‌شود. این بررسی را حذف نکنید.

### ۷-۴ تا ۷-۶. انجام شد

ساخت حساب کارکنان و بازنشانی رمز (بند ۵-۵)، مدیر سراسری پلتفرم (بند ۵-۴) و سقف ورود پشت پراکسی (بند ۶-۲) در این نسخه پیاده و آزموده شده‌اند. آزمون با سرویس پیامک واقعی و پراکسی واقعی شما هنوز لازم است. روی سرور با تنظیم محیط `Development` شرط‌ها را دور نزنید.

### ۷-۷. ذخیرهٔ فایل و اسکن ـ مانع بارگذاری مدرک

رابط‌ها `IPrivateFileStore` و `IFileScanner` در `src/Modules/InsuranceClaims.Modules.Doc/Contracts` و پیاده‌سازی موجود در `Providers/PrivateFiles.cs` است. قرارداد درگاه:

| سرویس | درخواست | پاسخ لازم |
|---|---|---|
| Storage | `PUT /v1/objects/{tenant}/{file}` با `If-None-Match: *` و محتوای رمزشده | `201`، بدون جایگزینی فایل موجود |
| Storage | `GET` همان مسیر | `200`، حداکثر ۱۱ مگابایت |
| Storage | `DELETE` همان مسیر | `204` |
| Scanner | `POST /v1/scan` با محتوای خام | `{"status":"clean" یا "infected","sha256":"<۶۴ رقم هگز بزرگ>","evidence":"<UUID بدون خط تیره>"}` |

شناسه‌های مسیر ۳۲ رقم هگز کوچک هستند. مهلت هر دو ۲۰ ثانیه است. Storage بدون `KeyRing` شروع نمی‌شود. فایل تا نتیجهٔ `clean` با همان هش، قرنطینه می‌ماند.

### ۷-۸. ارسال دوبارهٔ کد با شمارش معکوس ـ انجام شد

کاری از شما نمی‌خواهد، جز آزمون با پیامک واقعی (بخش ۱۰). بدون Migration.

| موضوع | رفتار |
|---|---|
| کارکنان، مدیر سراسری و رمز موقت | `POST /api/auth/staff/resend`، بدون بدنه، با CSRF و کوکی همان مرحله. رمز و CAPTCHA دوباره پرسیده نمی‌شود |
| ورود شخصی | همان `POST /api/auth/personal/sign-in` |
| فاصله | ۶۰ ثانیه میان دو کد |
| سقف | سه کد در ده دقیقه برای هر حساب، و در ورود شخصی برای هر شماره و کارگزاری. کارکنان پس از آن رمز و CAPTCHA می‌دهند، کاربر شخصی صبر می‌کند |
| عمر اجازه | ده دقیقه از زمان رمز. کد تازه، زمان رمز را تمدید نمی‌کند |
| خطاها | شمارندهٔ کد نادرست به کد تازه منتقل می‌شود. پنج خطا، ۱۵ دقیقه قفل |
| بررسی دوباره | حساب، رمز، عضویت یا نقش سراسری، دامنه و موبایل پیش از هر ارسال |

پاسخ‌ها:

| پاسخ | معنی |
|---|---|
| `202` | `expiresAt`، و اگر کد دیگری ممکن است `resendAt`. برای کارکنان `maskedPhone` مانند `0912***4567`، فقط پس از رمز درست |
| `401 password_required` | از رمز شروع کنید. برای هر علتی یکی است و علت را نمی‌گوید. علت در ممیزی با نام `Session.ResendCode` است |
| `429 otp_requested_too_soon` | زود است. تنها پاسخی که `Retry-After` دارد. پراکسی این هدر را حذف نکند |
| `429 otp_temporarily_locked` | پس از پنج کد نادرست |
| `503 authentication_unavailable` | پیامک تأیید نشد. کد قبلی هم باطل شده است |

- هر کاربر در ده دقیقه تا سه پیامک می‌گیرد. در سهمیهٔ کاوه‌نگار حساب کنید. ارسال خودکارِ دوباره در Adapter نگذارید (بند ۷-۱)، چون شمارش برنامه آن را نمی‌بیند.
- اگر `Identity__PhoneProtectionKey` نادرست باشد، ورود کار نمی‌کند و `maskedPhone` هم نمی‌آید.
- کوکی مرحلهٔ کد یک بخش بیشتر دارد. ورودی که هنگام نصب نیمه‌کاره بوده با همان کد کامل می‌شود، ولی کد دوم را با رمز می‌گیرد.

### ۷-۹. تعداد کل در فهرست پرونده ـ انجام شد

`GET /api/cases` فیلد `total` دارد: همهٔ پرونده‌های همان کارگزاری با همان فیلترها، مستقل از صفحه. صفحهٔ آخر آن را بدون پرس‌وجوی دوم می‌داند و صفحه‌های دیگر یک `COUNT` با همان شرط‌ها اجرا می‌کنند. با رشد داده، این پرس‌وجو را هم در پایش بگذارید.

دو مورد دیگر از سمت سرور، بدون Migration و بدون مجوز تازه:

- `GET /api/intakes/summary` فقط عدد `waiting` را می‌دهد: تحویل‌های حادثه‌ای که منتظر تصمیم‌اند. همان مجوز `Intake.Decide` را می‌خواهد. چون هیچ تحویلی را نشان نمی‌دهد، رخداد مشاهده ثبت نمی‌کند. خواندن خود صف مانند قبل ممیزی می‌شود.
- ردیف گزارش‌های کارگزاری `caseId` دارد، فقط اگر کاربر مجوز `Case.Read` هم داشته باشد. گزارش بیمه‌گر، ارزیاب و پلتفرم آن را ندارند.

### ۷-۱۰. نقشه، گزارش و کارایی

- **نقشهٔ نشان (اختیاری):** `tools/NeshanFrame` را روی مبدأ HTTPS جدا بگذارید و `index.js` و `index.css` نسخهٔ رسمی SDK و `settings.json` با `appOrigin` و `mapKey` را اضافه کنید. حساب، تعرفه و مجوز تجاری احراز نشده است. نشانی دستی بدون نقشه کار می‌کند.
- **خروجی Excel و PDF:** بسته است تا مرجع مجوز (`POST {Origin}/v1/report-authority`) با `status` برابر `authorized` و همان `nonce` و `template` پاسخ دهد و ستون‌ها و ماسک هر نقش تصویب شود. برای PDF:

```powershell
dotnet restore tools/PrivatePdf --locked-mode
dotnet publish tools/PrivatePdf -c Release --no-restore -o artifacts/worker
& .\artifacts\worker\playwright.ps1 install chromium --only-shell
Get-FileHash .\artifacts\worker\PrivatePdf.exe -Algorithm SHA256
```

  **مرورگر برای هر حساب ویندوز جداست.** حسابی که برنامه را روی سرور اجرا می‌کند (هویت Application Pool) باید Chromium بی‌سر را در پروفایل خودش داشته باشد، وگرنه خروجی PDF ساخته نمی‌شود. PowerShell را **با همان حساب** باز کنید و از پوشهٔ نصب کارگر، یک بار و پس از هر تغییر نسخهٔ کارگر، اجرا کنید:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\playwright.ps1 install chromium --only-shell
```

  مرورگر در `%LOCALAPPDATA%\ms-playwright` همان حساب نصب می‌شود. در Application Pool گزینهٔ `Load User Profile` را `True` بگذارید. متغیر `PLAYWRIGHT_BROWSERS_PATH` اثری ندارد، چون برنامه آن را به کارگر نمی‌دهد. دسترسی شبکهٔ فرایند کارگر هم باید در سیستم‌عامل بسته باشد.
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
| C-02 CAPTCHA | نسخهٔ داخلی آماده است. پذیرش سطح حفاظت پایه و آزمون روی سرور مقصد | مالک و امنیت |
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

### ۷-۱۳. صفحهٔ سادهٔ پرونده و وضعیت ارزیابی ـ انجام شد

کاری از شما نمی‌خواهد، جز باز بودن مسیر. Migration، تنظیم، مجوز یا قاعدهٔ گردش کار تازه‌ای ندارد.

**مسیر تازه: `GET /api/cases/{caseId}/assessment/status`**

| موضوع | رفتار |
|---|---|
| مجوز | همان `Assessment.Read` و همان جداسازی کارگزاری‌ها که `GET /api/cases/{caseId}/assessment` دارد |
| پاسخ `200` | فقط دو فیلد، مانند `{"status":"ReportSubmitted","turn":"You"}`، با `Cache-Control: no-store`. محتوای گزارش، مبلغ، نام، تاریخ یا شناسه ندارد |
| `status` | `NotReady`، `BodilyOnly`، `NotOffered`، `Offered`، `OfferEnded`، `Accepted`، `InProgress`، `AwaitingDocuments`، `ReportSubmitted` یا `ReportApproved` |
| `turn` | `You` فقط برای دارندهٔ مجوز قدم بعدی، وگرنه `Broker`، `Assessor` یا `None` |
| خطاها | `401` بدون نشست، `403` بدون مجوز، `404` برای پروندهٔ ناموجود یا کارگزاری دیگر |
| ممیزی | رویداد `Assessment.ReadReportHistory` ثبت نمی‌شود، چون هیچ گزارشی خوانده نمی‌شود. خواندن کامل ارزیابی مانند قبل ثبت می‌شود |
| قرارداد | `src/Web/InsuranceClaims.Host/wwwroot/openapi/assessments.json` |

این پاسخ فقط راهنماست. هر فرمان، وضعیت و مجوز را خودش دوباره بررسی می‌کند.

**صفحهٔ پرونده**

- کادر «قدم بعدی» بالای صفحه مرحله، نوبت و یک دکمه را نشان می‌دهد. دکمه فقط بخش مربوط را باز می‌کند و فرمانی اجرا نمی‌کند. صفحهٔ ارزیاب و بیمه‌گر هم همین کادر را دارند.
- نُه بخش در پنج تب آمده‌اند: «حادثه و افراد»، «مدارک»، «بررسی و ارزیابی»، «خسارت و پرداخت» و «تاریخچه». پیوند `cases/{caseId}?tab=<بخش>` همان بخش را باز می‌کند.
- واژه‌های رابط ساده‌تر شده‌اند. کدها، مقدارهای API و ممیزی همان است. عنوان‌های خروجی Excel و PDF هنوز واژه‌های قبلی را دارند.
- باز کردن پروندهٔ تأییدشده یک درخواست به مسیر بالا و گاهی یکی هم به `GET /api/cases/{caseId}/claims` می‌فرستد. **برای اپراتور پاسخ `403` همین درخواست دوم عادی است.** در پایش، آن را خطا یا حمله نشمارید.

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
| `/health/ready` با ۲۰۰ `Degraded` | کلید یا یکی از سرویس‌های OTP، ذخیره، اسکن، پیامک یا صف آماده نیست |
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
3. نسخهٔ قبلی را فقط اگر با ساختار جدید پایگاه سازگار است اجرا کنید. نسخه‌های `7064145`، `003ab8e` و `dacf97a` با همین پایگاه بدون هیچ تغییری کار می‌کنند. نسخهٔ قدیمی‌تر `1bcc630` هم کار می‌کند، ولی رمز موقت را رمز عادی می‌داند. پیش از بازگشت به آن، حساب‌های دارای `TemporaryPasswordExpiresAt` را بررسی کنید. ستون یا جدول را حذف نکنید و Migration معکوس اجرا نکنید، چون داده از بین می‌رود.
4. اگر داده باید برگردد، پایگاه، فایل و کلید را با هم از همان نقطه بازیابی کنید و پیش از بازگشایی، پرداخت‌ها، ممیزی و صف را تطبیق دهید.

**چند سرور.** اجرای هم‌زمان چند نمونه آزموده نشده است. با یک نمونه شروع کنید. **بیش از یک نمونه یا Worker Process نشست چسبنده می‌خواهد** (بند ۶-۵). سقف درخواست و سهمیهٔ نقشه برای هر فرایند جداست.

## ۱۰. کنترل پس از نصب

- [ ] `/health/live` برابر `Healthy` و `/health/ready` برابر `Healthy`، در نشانی عمومی و با TLS معمولی.
- [ ] HTTP به HTTPS هدایت می‌شود و Host ناشناخته ۴۰۰ یا ۴۰۴ می‌گیرد. در نصب زیر مسیر، نشانی بدون پیشوند ۴۰۴ می‌دهد.
- [ ] درخواست با هدر جعلی `X-Forwarded-Host` از بیرون اثری ندارد و پورت داخلی از بیرون بسته است.
- [ ] `/api/platform/providers` و `/api/cases` بدون ورود ۴۰۱ می‌دهند.
- [ ] فرم ورود پرسش جمع را نشان می‌دهد. پاسخ نادرست رد می‌شود و پرسش تازه می‌آید. پاسخ درست با رقم فارسی و لاتین پذیرفته می‌شود. ده ورود پیاپی با پاسخ درست، هیچ‌کدام `captcha_rejected` نمی‌گیرد (درستی تک‌نمونه یا نشست چسبنده).
- [ ] کد پیامکی می‌رسد، یک‌بار مصرف است، پس از ۵ دقیقه و پس از ۵ خطا کار نمی‌کند، و در هیچ لاگی دیده نمی‌شود.
- [ ] «ارسال دوبارهٔ کد» پس از ۶۰ ثانیه پیامک تازه می‌فرستد و کد قبلی کار نمی‌کند. پس از سومین کد، کارمند به مرحلهٔ رمز برمی‌گردد و ورود شخصی زمان انتظار را نشان می‌دهد. پاسخ ۴۲۹ از پشت پراکسی `Retry-After` دارد.
- [ ] مدیر نخست وارد می‌شود و اجرای دوم `bootstrap-first-admin` رد می‌شود.
- [ ] مدیر سراسری با رمز و کد وارد می‌شود، اجرای دوم `bootstrap-platform-admin` رد می‌شود و SID اجراکننده در ممیزی دیده می‌شود.
- [ ] مدیر کارگزاری حساب تازه می‌سازد. عضو با رمز موقت و کد، رمز تازه می‌سازد و وارد می‌شود. پس از بازنشانی، نشست قبلی او بسته است.
- [ ] ۲۰ کاربر با IPهای متفاوت در یک دقیقه از پشت پراکسی وارد می‌شوند. درخواست با `X-Forwarded-For` جعلی از بیرون، سقف همان کاربر را دور نمی‌زند (بند ۶-۲).
- [ ] پروندهٔ ساختگی از پیش‌نویس تا ثبت و ارزیابی پیش می‌رود. فایل PDF بارگذاری، اسکن و دانلود می‌شود و فایل آزمایشی EICAR رد می‌شود.
- [ ] در همان پرونده، کادر «قدم بعدی» پس از هر مرحله عوض می‌شود و مرحله و نوبت درست را نشان می‌دهد. `/api/cases/{caseId}/assessment/status` بدون ورود ۴۰۱ می‌دهد.
- [ ] کاربر کارگزاری دوم، پرونده و فایل کارگزاری اول را نمی‌بیند.
- [ ] پس از راه‌اندازی دوبارهٔ برنامه، نشست‌ها و فایل‌های قبلی باز می‌شوند (درستی `KeyRing`).
- [ ] اعلان درون‌برنامه‌ای پس از درخواست مدرک ساخته می‌شود و صف `Pending` خالی می‌شود.
- [ ] پشتیبان گرفته و در محیط جدا بازیابی شد و زمان آن ثبت شد.
- [ ] هش بستهٔ نصب‌شده و کامیت ثبت شد.

## ۱۱. وضعیت واقعی آزمون

**این نسخه (صفحهٔ سادهٔ پرونده و وضعیت ارزیابی).** کد آزموده‌شده کامیت `2186c6f1a0f16bc48de74d1ca39134729d1bb4c0` است و کامیت‌های بعد از آن فقط سند و تصویر اضافه کرده‌اند. فقط آزمون‌های مرتبط با تغییر اجرا شدند، روی Windows 11 و LocalDB با سطح سازگاری ۱۵۰، ۲۰۲۶-۱۲-۲۶:

| آزمون‌های اجراشده روی این نسخه | پاس | شکست | رد |
|---|---:|---:|---:|
| Client، کامل | ۳۳۲ | ۰ | ۰ |
| Architecture، کامل | ۴۳ | ۰ | ۰ |
| Setup، کامل | ۴ | ۰ | ۰ |
| طراحی: `UiDesignTests` و `UiHostTests` | ۷۸ | ۰ | ۰ |
| `AuthorizationPolicyTests`، `OpenApiContractTests`، `TenantApiGateTests` و `AssessmentValidationTests` | ۱۶۸ | ۰ | ۰ |
| `SqlAssessmentTests` با SQL، بدون سفر مرورگر آن | ۲۰ | ۰ | ۰ |
| پنج سفر Chromium با API شبیه‌سازی‌شده (foundation، assessment، claims، finance و portal)، هرکدام در ریشه و زیر `/insuranceclaims` | ۱۰ | ۰ | ۰ |
| دو سفر کامل Chromium با SQL (پرونده و ارزیابی)، هرکدام در ریشه و زیر `/insuranceclaims` | ۴ | ۰ | ۰ |

**روی این نسخه اجرا نشده:** بقیهٔ آزمون‌های Integration، از جمله `SqlEnvironmentTests` و دیگر کلاس‌های SQL، اجرای کامل `Test-V1Candidate.ps1` با حساب `IC_Developer` و SQL Server 2019، و Staging. **آخرین اجرای کامل روی `f661102` بود** (جدول «آخرین آزمون کامل» زیر). از آن کامیت تا این نسخه، در سمت سرور فقط همین مسیر خواندنی، فایل قرارداد آن و `app.css` عوض شده‌اند. بقیهٔ تغییر کد در رابط کاربری و آزمون‌هاست.

**بستهٔ `7064145` (بازطراحی رابط و ارسال دوبارهٔ کد)**، روی Windows 11 و LocalDB با سطح سازگاری ۱۵۰، ۲۰۲۶-۱۲-۲۶:

| مجموعه | پاس | شکست | رد |
|---|---:|---:|---:|
| Client | ۲۴۲ | ۰ | ۰ |
| Architecture و Setup | ۴۷ | ۰ | ۰ |
| Integration کامل، با SQL، کارگر PDF و Chrome | ۱۱۹۷ | ۵ | ۰ |
| دو سفر کامل Chrome با SQL، بار دوم زیر `/insuranceclaims` | ۲ | ۰ | ۰ |

- پنج شکست همان `SqlEnvironmentTests` است که حساب محدود `IC_Developer` را می‌خواهد و در اجرای کامل زیر با همان حساب پاس شد.
- آزمون‌ها در چند فرایند موازی اجرا شدند و هر آزمون یک بار شمرده شده است.
- آزمون‌های ارسال دوباره این‌ها را پوشش می‌دهند: فاصلهٔ ۶۰ ثانیه، سه کد در ده دقیقه، ده دقیقه پس از رمز، انتقال شمارندهٔ خطا و قفل، سقف IP، CSRF، تعلیق حساب و عضویت، تغییر رمز و موبایل، لغو نقش سراسری، کوکی دستکاری‌شده، دامنهٔ دیگر، دو درخواست هم‌زمان، شکست تحویل و یکسانی پاسخ برای حساب موجود و ناموجود.
- **پس از این جدول، محل اتصال کاوه‌نگار اضافه شد** (بندهای ۴-۳، ۷-۱ و ۷-۲). فقط آزمون‌های مرتبط دوباره اجرا شدند: ۱۴۰ آزمون Integration بدون SQL و ۴۷ آزمون Architecture و Setup، همه پاس. خروجی انتشار در حالت Production هم اجرا شد: با تنظیم پیش‌فرض بالا آمد و با کاوه‌نگار روشن ولی بدون کد ارسال، چه از متغیر محیطی و چه از `appsettings.Production.json`، شروع نشد و کلید در خروجی نیامد. هیچ پیامک واقعی فرستاده نشده است.
- **سپس CAPTCHA داخلی اضافه شد** (بند ۷-۳) و آزمون‌های مرتبط اجرا شدند، همه پاس: ۲۵۴ آزمون Client، ۴۷ آزمون Architecture و Setup، ۲۱۳ آزمون Integration بدون SQL، ۱۳۱ آزمون با SQL، شش آزمون Chrome با API شبیه‌سازی‌شده و سفر کامل Chrome با SQL، در ریشه و زیر مسیر، که پرسش واقعی را حل می‌کند. پوشش: سه نوع رقم، یک‌بارمصرفی و هم‌زمانی، انقضا، عمل دیگر، نبود پاسخ در داده‌ها، سقف جدا، ماندن قفل حساب، چهار اندازهٔ صفحه، تضاد رنگ روشن و تاریک. خروجی انتشار در حالت Production هم پرسش داد، درخواست سی‌ویکم را ۴۲۹ کرد و با کلید توسعه شروع نشد. چند نمونه آزموده نشده است.
- **اجرای مالک روی `8d0c91f` با `Test-V1Candidate.ps1` دو شکست از ۱۲۴۷ آزمون داشت.** هر دو در خود آزمون بودند، نه در برنامه: فهرست مجوزها مسیر تازهٔ پرسش امنیتی را نداشت و آزمون مرورگر گاهی پاسخ صفحهٔ قبلی را می‌خواند. اصلاح شدند و آزمون مرورگر هشت بار در ریشه و هشت بار زیر مسیر پاس شد. اجرای کامل روی نسخهٔ اصلاح‌شده، `2222345`، پاس شد (جدول دوم زیر).

**آخرین آزمون کامل، نسخهٔ `f661102` (بستهٔ `7064145`)، با حساب محدود.** مالک محصول `Test-V1Candidate.ps1` را روی کامیت `f6611020e409f3cbfb4c6ab0cb459b46dcb5e3c1`، با حساب `IC_Developer` و SQL Server 2019 دستگاه توسعه اجرا کرد. همهٔ مجموعه‌ها پاس شدند:

| مجموعه | نتیجه |
|---|---|
| Client | ۲۶۴ از ۲۶۴ |
| Architecture | ۴۳ از ۴۳ |
| Setup | ۴ از ۴ |
| Integration کامل با SQL، شامل پنج آزمون `SqlEnvironmentTests` | ۱۲۶۱ از ۱۲۶۱ |
| سفر مرورگر در ریشه و زیر مسیر (`Browser` و `BrowserMounted`) | پاس |
| سفر ارزیابی در ریشه و زیر مسیر (`Assessments` و `AssessmentsMounted`) | پاس |
| Staging | **اجرا نشده** |

کامیت `7064145` پس از `f661102` فقط همین سند را تغییر داده است و کد آن همان کد آزموده‌شده است.

**آزمون کامل نسخهٔ `2222345` (بستهٔ `003ab8e`) با حساب محدود.** مالک محصول `Test-V1Candidate.ps1` را روی کامیت `2222345d3fff58c5d1faed78ec7a7cae066dd479`، با حساب `IC_Developer` و SQL Server 2019 دستگاه توسعه اجرا کرد. همهٔ مجموعه‌ها پاس شدند:

| مجموعه | نتیجه |
|---|---|
| Client | ۲۵۴ از ۲۵۴ |
| Architecture | ۴۳ از ۴۳ |
| Setup | ۴ از ۴ |
| Integration کامل با SQL، شامل پنج آزمون `SqlEnvironmentTests` | ۱۲۴۸ از ۱۲۴۸ |
| سفر مرورگر در ریشه و زیر مسیر (`Browser` و `BrowserMounted`) | پاس |
| سفر ارزیابی در ریشه و زیر مسیر (`Assessments` و `AssessmentsMounted`) | پاس |
| Staging | **اجرا نشده** |

کامیت `003ab8e` پس از `2222345` فقط همین سند را تغییر داده است.

**نسخهٔ `1b0bed2` (V1-F04-UX06، بستهٔ `dacf97a`)**، روی Windows 11 و LocalDB با سطح سازگاری ۱۵۰:

| مجموعه | پاس | شکست | رد |
|---|---:|---:|---:|
| Client، Architecture و Setup | ۲۳۹ | ۰ | ۰ |
| Integration کامل، با SQL، کارگر PDF و Chrome | ۱۱۳۷ | ۵ | ۲ (سفرهای ردیف بعد) |
| چهار سفر کامل Chrome با SQL، در ریشه و زیر `/insuranceclaims` | ۴ | ۰ | ۰ |

پنج شکست همان `SqlEnvironmentTests` است که حساب محدود `IC_Developer` را می‌خواهد و در اجرای زیر با همان حساب پاس شد. آزمون‌های تازه موفقیت و رد را پوشش می‌دهند: نقش نادرست، نبود MFA یا CSRF، سازمان دیگر، حساب مشترک، موبایل خود مدیر، رمز موقت منقضی، `X-Forwarded-For` جعلی و نامعتبر، و اجرای دوباره و هم‌زمان فرمان مدیر سراسری. خروجی انتشار در حالت Production هم اجرا شد: اسکریپت پایگاه دو بار پیاپی، رد فرمان‌ها برای کاربر غیرعضو، توقف با تنظیم نادرست پراکسی و سقف جدا برای هر کاربر پشت پراکسی.

**آزمون کامل نسخهٔ `1b0bed2` با حساب محدود.** مالک محصول `Test-V1Candidate.ps1` را روی کامیت `1b0bed2cc1c272452a6dff57038860b336b2c6e0`، با حساب `IC_Developer` و SQL Server 2019 دستگاه توسعه اجرا کرد. همهٔ مجموعه‌ها پاس شدند:

| مجموعه | نتیجه |
|---|---|
| Client | ۱۹۲ از ۱۹۲ |
| Architecture | ۴۳ از ۴۳ |
| Setup | ۴ از ۴ |
| Integration کامل با SQL، شامل پنج آزمون `SqlEnvironmentTests` | ۱۱۴۲ از ۱۱۴۲ |
| `Browser`، `BrowserMounted`، `Assessments` و `AssessmentsMounted` | پاس |
| Staging | **اجرا نشده** |

**خطای شبکه در پایان اجرا:** اسکریپت پس از پاس‌شدن همهٔ مجموعه‌ها، در کنترل پایانی SHA مخزن راه دور متوقف شد، چون نام `github.com` در آن لحظه پیدا نشد. این خطا به کد یا آزمون‌ها مربوط نیست. همان کنترل بعداً جداگانه با `git ls-remote` انجام شد و SHA شاخهٔ راه دور دقیقاً `1b0bed2cc1c272452a6dff57038860b336b2c6e0` بود. پس از آن نقطه فقط بخش Staging باقی می‌ماند که به نشانی محیط Staging نیاز دارد و اجرا نشده است.

**پیامک و CAPTCHA در آزمون‌های این نسخه شبیه‌سازی شده‌اند.**

**نسخهٔ `eebc861`.** نتایج زیر از کامیت `eebc861` و اجرا **داخل بستهٔ استخراج‌شده** در یک پوشهٔ تازه به دست آمده است:

| مجموعه | پاس | شکست | رد |
|---|---:|---:|---:|
| Restore قفل‌شده، ساخت Release و انتشار | موفق، بدون خطا | ۰ | ۰ |
| Client | ۱۸۹ | ۰ | ۰ |
| Architecture | ۴۳ | ۰ | ۰ |
| Setup | ۴ | ۰ | ۰ |
| Integration بدون SQL، شامل کارگر PDF و ۱۰ آزمون Chrome با API شبیه‌سازی‌شده | ۷۱۲ | ۰ | ۰ |
| Integration با SQL، شامل دو سفر کامل Chrome | ۳۶۷ | ۵ | ۰ |
| **جمع آزمون‌های متمایز** | **۱۳۱۵** | **۵** | **۰** |

پنج شکست همگی در `SqlEnvironmentTests` هستند. این آزمون‌ها حساب محدود `IC_Developer` بدون نقش سرور را می‌خواهند و این اجرا با حساب دیگری بوده است. همین آزمون‌ها در اجرای زیر با حساب محدود پاس شدند. دو سفر مرورگر هم در ریشه و هم زیر `/insuranceclaims` پاس شدند.

**آزمون کامل نسخهٔ `1bcc630` با حساب محدود.** اسکریپت `Test-V1Candidate.ps1` روی کامیت `1bcc63015dd8b3c4d96f205393c448a5c078a517`، با حساب `IC_Developer` و SQL Server 2019 دستگاه توسعه، به‌طور کامل پاس شد:

| مجموعه | نتیجه |
|---|---|
| Client، Architecture و Setup | ۲۳۶ از ۲۳۶ |
| Integration کامل با SQL | ۱۰۸۲ از ۱۰۸۲ |
| سفر مرورگر در ریشه و زیر مسیر (`Browser` و `BrowserMounted`) | پاس |
| سفر ارزیابی در ریشه و زیر مسیر (`Assessments` و `AssessmentsMounted`) | پاس |
| Staging | **اجرا نشده** |

در اجرای قبلی، روی کامیت `eebc861`، یک آزمون از ۱۰۸۲ شکست خورد: `ReportFileTests.PrivateWorkerRendersOnlyLocalSyntheticTables`. علت، نبود مرورگر بی‌سر Playwright در پروفایل ویندوز آن حساب بود، نه ایراد کد. روی سرور هم همین نیاز وجود دارد (بند ۷-۱۰).

کنترل ساختار هشت نمونهٔ گزارش (`scripts/Test-ReportSamples.ps1`) هم پاس شد. فایل‌های نمونه با دادهٔ ساختگی در `docs/samples/v1-f02` بسته‌اند و فقط برای همین کنترل آمده‌اند.

**بررسی ایمنی روی خروجی انتشار در حالت Production:** هر پنج کلید توسعه مانع شروع شدند. مقدار توسعهٔ CAPTCHA رد شد. فرمان‌های `migrate-database` و `grant-member-administration` رد شدند. `bootstrap-platform-admin`، `create-staff-account` و `reset-staff-password` برای کاربر بیرون از گروه استقرار رد شدند. تنظیم ناقص سرویس، حلقهٔ کلید یا مسیر مانع شروع شد. **نبود رشتهٔ اتصال یا کلیدها مانع شروع نمی‌شود**، ولی ورود بسته می‌ماند و `/health/ready` آن را نشان می‌دهد.

**اجرا نشده:** Staging و هر آزمونی روی سرور مقصد. OTP، پیامک، CAPTCHA بیرونی، ذخیره، اسکن و نقشهٔ واقعی، IIS، دامنه و گواهی واقعی، چند سرور، بار، آزمون نفوذ، پشتیبان و بازیابی هیچ‌کدام اجرا نشده‌اند.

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
