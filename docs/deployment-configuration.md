# استقرار و بازیابی Backend

## F03

[چک‌لیست واحد مالک](V1_F03_OWNER_CHECKLIST.md) کلیدها، گزینه‌ها و شواهد لازم را مشخص می‌کند. اینجا قرارداد فنی پیاده‌شده و روش اجرای تیم استقرار است. قرارداد درگاه متعلق به این محصول است و سازگاری مستقیم فروشنده با آن احراز نشده است.

### قرارداد خصوصی

همهٔ فراخوانی‌ها HTTPS از سرور، Bearer مستقل، بدون cookie و redirect و proxy خودکار، بدون ثبت بدنه، سقف اتصال ۳ ثانیه، پاسخ JSON منفرد بدون کلید تکراری تا ۱۶ KiB، مهلت ۵ ثانیه جز فایل و اسکن ۲۰ ثانیه. درگاه باید با مقصد ثابت و محدودیت egress و منع لاگ payload و tracing حساس اجرا شود. تکرار خودکار در سطح برنامه نداریم. لغو درخواست به I/O منتقل می‌شود. درخواست‌های POST جز اسکن از JSON با نام‌های camelCase استفاده می‌کنند و فقط HTTP 200 با رسید معتبر پذیرفته است. برای سامانهٔ اختصاصی فقط حساب سرویس همان محیط مجاز است.

| قابلیت | درخواست به مبدأ همان خدمت | تأیید لازم |
|---|---|---|
| OTP | POST /v1/otp، destination بین‌المللی، code، expires دارای offset، Idempotency-Key تصادفی در قالب Guid N | status برابر accepted یا delivered. مصرف و TTL و نرخ در IAM باقی است. خطا یا قطع بدون ارسال مجدد، درخواست بعدی تنها طبق سیاست challenge. |
| اعلان | POST /v1/notices، destination محلی ۱۱ رقم، text عمومی ثابت، Idempotency-Key برابر NotificationId در قالب N | status یکی از accepted، delivered، rejected. نگاشت Accepted، Delivered، Failed. حمل‌ونقل مبهم یا پاسخ دیگر Unknown. فروشنده باید کلید را در تمام طول دورهٔ نگهداری یکتا بداند و جست‌وجوی رسید ممکن باشد. تغییر خودکار Accepted پس از پاسخ، polling یا webhook فروشنده پیاده نشده. |
| CAPTCHA | POST /v1/captcha/consume، response، action برابر signin یا fresh و host از مسیریابی معتبر | status برابر consumed، host و action دقیق و issuedAt با offset در پنج دقیقهٔ گذشته. صدور و مصرف اتمیک توکن تک‌استفادهٔ مقید به چالش، دامنه و عمل در مرجع مشترک اجباری است. درگاه باید بازپخش هم‌زمان روی دو Host را رد کند. [محدودیت‌های نمونهٔ Turnstile](https://developers.cloudflare.com/turnstile/get-started/server-side-validation/) را هنگام بررسی تطبیق دهید. |
| مخزن | PUT /v1/objects/{tenantN}/{fileN} با If-None-Match ستاره و بایت رمز‌شده، GET و DELETE همان مسیر. شناسه‌های ۳۲رقمی hex کوچک | ایجاد انحصاری ۲۰۱، خواندن ۲۰۰ حداکثر ۱۱ MiB، حذف مجاز ۲۰۴. خطای عدم دسترسی یا مفقودی نباید محتوا برگرداند. رمزگشایی مقید به مسیر و سپس تطبیق یکپارچگی در DOC. حذف تحت Retention و Legal Hold مخزن محدود شود. |
| اسکن | POST /v1/scan با بدنهٔ خام و نوع PDF/PNG/JPEG حداکثر ۱۰ MiB فقط در محیط خصوصی تأییدشده | status برابر clean یا infected، sha256 بزرگ ۶۴رقمی، evidence شناسهٔ UUID غیرصفر بدون خط تیره. ورودی پاک فقط با شاهد منطبق، بقیه غیرقابل دریافت. اسکنر باید سند نسخهٔ موتور و امضا و زمان را زیر همین مرجع نگه دارد. |
| مجوز خروجی | POST /v1/report-authority شامل nonce جدید و release با accountId، organizationId، kind، scope، feature و template. kind به ترتیب Cases/Assessments/Referrals/Payments برابر ۰ تا ۳، audience به ترتیب Brokerage/Assessor/Insurer/Platform برابر ۰ تا ۳. scope دارای ownerTenantId، insurerOrganizationId، assessorAccountId و asOf است. | پاسخ authorized در status و تطابق nonce و template، بدون Cache. مرجع باید حق جاری همان حساب و رابطه و نسخه، قالب و دامنه را در هر بار احراز کند. قرارداد مرجع نهایی و آزمون ابطال زنده هنوز لازم است. |

**تحویل اعلان**. مصرف داخلی Outbox و ایجاد اعلان یکتا با هم Commit می‌شوند. نبود SMS مانع صندوق نیست. برای مسیرهای مجاز و درگاه تنظیم‌شده، SmsState از Pending به Unknown پیش از تماس خارجی تغییر می‌کند. Worker هر ۱۵ ثانیه تا ۲۵ کلید را بررسی می‌کند. فقط مالک فعال و عضویت یا پیوند جاری همان مخاطب و همان منبع، شمارهٔ جاری احراز‌شده و پرچم معتبر از زمان رخداد قابل ارسال‌اند. سلب حق یا تغییر مؤثر تنظیم از زمان رویداد به Suppressed می‌رسد. هیچ متن رویداد، مبلغ یا شناسهٔ پرونده منتقل نمی‌شود. خطای داخل تراکنش صندوق تابع زمان‌بندی Outbox پیشین است. Unknown حتی در قطع بین تصاحب و ارسال نیازمند تطبیق دستی است. برای توقف، پرچم را ببندید، مصرف‌کننده را متوقف و با مرجع Vendor تطبیق دهید. هرگز با UPDATE عمومی صف را Pending نکنید.

**سرویس‌های شاهد**. در IAM کلید و OTP، IFreshMfaEvidence و نشست با شواهد هویتی تخصصی یکسان نیستند. پورت‌های IPersonalRegistrationEvidence، IPersonalCaseEvidence، IRepresentationEvidence، IBodilyEvidence، IDocumentRequestReviewEvidence، IRelationshipApprovalEvidence، IInitialInsurerAdministratorEvidence، IOrganizationReactivationEvidence، IClaimReferralEvidence، IClaimCancellationAuthority، IClaimDispositionEvidence، IApprovedAmountEvidence، IAllocatedAmountEvidence، ICurrentRecipientEvidence، IVerifiedExternalPaymentEvidence، IPaymentChangeEvidence، IPaymentDiscrepancyEvidence، IObjectionDeterminationEvidence و ICaseClosureEvidence طبق قرارداد ماژول خود باقی‌اند. هیچ قبول عمومی یا مرجع جعلی برای آن‌ها اضافه نشده است. IOutboxPublisher عمومی نیز انتخاب نشده است. مصرف محلی IInAppNotificationConsumer، ISmsGateway و IOtpDelivery سه مسیر مستقل‌اند.

### قاب‌ها و دادهٔ مکان

برنامه در CSP فقط frame-src مبدأ مجاز را اضافه می‌کند. برای هر نصب از مبادی مستقل با HTTPS معتبر، بدون Cookie مشترک، frame-ancestors محدود به مبدأ نصب و Referrer-Policy برابر no-referrer استفاده کنید. مبدأ برنامه و مبدأ قاب‌ها نباید یکسان باشند. فرم CAPTCHA در ریشهٔ FrameOrigin با #signin یا #fresh باز می‌شود. قاب فقط به مبدأ دقیق والد با postMessage پیام‌های {action,type:"ready"}، {action,type:"proof",token} یا {action,type:"error"} بدهد. توکن در URL نباشد. شاهد دریافت‌شده در سرور مصرف می‌شود. widget و endpoint واقعی باید توسط ارائه‌دهنده تطبیق داده شوند.

[راهنمای منتشرشدهٔ SDK نشان](https://www.npmjs.com/package/%40neshan-maps-platform/mapbox-gl?activeTab=readme) نمونهٔ Map، mapKey و neshanVector را دارد. بستهٔ ۱٫۱٫۵ و مثال CDN نسخهٔ ۱٫۱٫۳ یکسان نیستند. دسترسی مستقیم به پرتال رسمی برای راستی‌آزمایی تعرفه، API، مجوز و دامنه‌های tile میسر نشد. تا حصول شاهد، نصب نکنید. پس از تأیید، فایل‌های [قاب](../tools/NeshanFrame/) را همراه index.js و index.css نسخهٔ مصوب و settings.json شامل appOrigin بدون اسلش آخر و mapKey عمومی محدودشده در ریشهٔ مبدأ مستقل میزبانی کنید. برای هر مبدأ والد تنظیم مستقل لازم است. در قاب script-src فقط self، style-src و worker-src محدود به نیاز نسخهٔ بازبینی‌شده، connect-src و img-src فقط self و فهرست دقیق سرورهای رسمی tile مصوب باشد. از wildcard، دسترسی geolocation و کلید REST در مرورگر اجتناب کنید. appOrigin و قرارداد دامنهٔ SDK باید با حساب واقعی منطبق باشند.

فقط مختصات مرکز و عبارت مکان یا نقطهٔ انتخابی مجاز به خروج از سرور به api.neshan.org هستند. قرارداد موجود GET /v3/search با q و GET /v5/reverse با lat و lng و هدر Api-Key را پیش از فعال‌سازی روی حساب مصوب تطبیق دهید. سقف هر پردازه با restart بازنشانی می‌شود و مصرف SDK مرورگر را پوشش نمی‌دهد. هزینهٔ اضافی باید در حساب بسته باشد. متن را بدون نام و اطلاعات پرونده وارد کنید. فقط پیش‌نویس کارگزاری با مجوز Case.UpdateDraft، CSRF، ممیزی و محدودیت ۲۰ درخواست در دقیقه قاب می‌گیرد. رکورد جدید ابتدا دستی یا ناقص ذخیره می‌شود. در تغییر پیش‌نویس، point شامل latitude از ۹۰- تا ۹۰ و longitude از ۱۸۰- تا ۱۸۰ حداکثر شش اعشار است. هنگام PUT حذف point مختصات را پاک می‌کند. ویرایش دستی نشانی نیز آن را پاک می‌کند. ثبت با نقطهٔ معتبر مستقل از تبدیل معکوس ممکن است. ورودی شخصی و بیمه‌گر همچنان دستی است.

### PDF و بازیابی امن

کارگر جداگانهٔ Windows در [tools/PrivatePdf](../tools/PrivatePdf/) را خارج از webroot و با ACL فقط خواندن و اجرا نصب کنید. مجوز پوشهٔ کل انتشار و مرورگر، فایل‌های جانبی و manifest امضاشده را علاوه بر SHA فایل exe احراز کنید. بررسی فایل exe به‌تنهایی تمام DLLها را پوشش نمی‌دهد. [مرورگر متناظر Playwright](https://playwright.dev/dotnet/docs/browsers) و قلم محلی را روی حساب سرویس فراهم کنید. با policy سیستم‌عامل خروجی شبکهٔ worker و فرزندان و دسترسی به فایل حساس، profile مشترک، dump و دسترسی کاربران دیگر به temp را ببندید. محدودیت CPU، حافظه و فرایند و پاک‌سازی temp را روی مقصد آزمایش کنید. یک رندر هم‌زمان در هر Host، stdin حداکثر ۲ MiB، مهلت ۳۰ ثانیه و خروجی حداکثر ۱۶ MiB است. sandbox فعال، اجرای JS صفحه و service worker و درخواست شبکه غیرفعال‌اند. HTML تنها از قالب escape شدهٔ سرور است. دسترسی شبکه در سطح OS، استخراج درست فارسی و مجوز تجاری و فونت هنوز شاهد مقصد می‌خواهند.

```powershell
dotnet restore tools/PrivatePdf --locked-mode -p:NuGetAudit=true
dotnet publish tools/PrivatePdf -c Release --no-restore -o artifacts/f03-worker
$env:PLAYWRIGHT_SKIP_BROWSER_GC='1'
& .\artifacts\f03-worker\playwright.ps1 install chromium --only-shell
$env:IC_PDF_WORKER=(Resolve-Path .\artifacts\f03-worker\PrivatePdf.exe).Path
Get-FileHash $env:IC_PDF_WORKER -Algorithm SHA256
dotnet test --project tests/InsuranceClaims.Integration.Tests -c Release --filter-class InsuranceClaims.Integration.Tests.ReportFileTests --filter-class InsuranceClaims.Integration.Tests.ProviderIntegrationTests
.\scripts\Test-ReportSamples.ps1
```

دستورها را با کنترل کد خروج هر مرحله اجرا کنید. [Data Protection](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0) با پوشهٔ محافظت‌شده، دامنهٔ جداگانه برای هر محیط و گواهی معتبر اجرا شود. گواهی رمزگذاری مخزن از TLS سرویس مجزا باشد. حذف کلید قدیم می‌تواند همهٔ نسخه‌های قدیمی را غیرقابل بازیابی کند. ابتدا بازیابی با کلید و گواهی آزمایشی قبلی را ثابت کنید. مسیر داده و ACL را روی هر گره یکسان و جدا از سایت نگه دارید. پیش از تغییر نام برنامه یا محل کلیدها، نشست‌ها و دسترسی به آرشیو را روی کپی ایزوله بسنجید.

### اجرای محدود و واکنش

```powershell
# Fresh IC_Developer terminal, SQL Server 2019 test only
.\scripts\Test-V1F03.ps1 -ExpectedSha '<delivery SHA>' -Sql
# Approved staging only, valid normal OS trust, use actual test hosts
.\scripts\Test-V1F03.ps1 -ExpectedSha '<delivery SHA>' -Staging 'https://shared.example.invalid/','https://shared.example.invalid/insuranceclaims','https://tenant.example.invalid/insuranceclaims'
```

آزمون SQL به ترتیب Providers، FeatureFlags، Browser و BrowserMounted را با کنترل‌های موجود اجرا می‌کند. SQL واقعی، نصب و Restore در این تحویل محلی اجرا نشده‌اند. آزمون HTTPS بدون redirect و بدون استثنای اعتماد است. پاسخ ۲۰۰ Degraded رد می‌شود. بررسی دستی مرورگر واقعی مقصد بدون SPKI و با پروتکل معمول، نگاشت Tenant اشتباه، دامنهٔ غیرفعال، هدر جعلی، CSRF و نشست متقاطع جداگانه لازم است. [پیکربندی پراکسی](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0) را با سیاست سخت‌گیرانهٔ Host تطبیق دهید.

```sql
SELECT SmsState, COUNT_BIG(*) AS Total, MIN(COALESCE(SmsUpdatedAt, CreatedAt)) AS OldestUtc
FROM dbo.Ntf_InAppNotification WHERE SmsState IS NOT NULL GROUP BY SmsState;
SELECT AvailabilityState, COUNT_BIG(*) AS Total FROM dbo.Doc_FileObject GROUP BY AvailabilityState;
```

در هر Unknown، خرابی اسکن یا شکست سلامت به مسئول نوبت هشدار بدهید. بدون چاپ پیام، توکن، فایل یا متن استثنا زمان UTC، SHA، شمار وضعیت‌ها و TraceId داخلی را ثبت کنید. در احتمال افشا، ترافیک یا مسیر خروجی و Worker متأثر را متوقف، مدارک را در مخزن محافظت‌شده حفظ و امنیت و مالک داده را مطلع کنید. بازگشایی به کنترل دسترسی، ممیزی و تطبیق صف نیاز دارد. بازگشت دو Migration جدید پس از درج داده، مختصات یا وضعیت تحویل را حذف می‌کند. پس از نوشتن، اصلاح رو به جلو یا بازیابی سازگار طبق [راهنمای Restore](https://learn.microsoft.com/en-us/sql/relational-databases/backup-restore/restore-and-recovery-overview-sql-server?view=sql-server-ver15) و رویهٔ بالا تحت کنترل DBA انجام شود. در M7 زمان واقعی بازیابی، فاصلهٔ آخرین نقطهٔ سالم، شمار فایل و صحت digest، کنترل نسخه و لغو، تأیید امنیت، نتیجهٔ بار و آزمون گواهی را کنار SHA وارد کنید.

این راهنما رویهٔ آماده‌شده برای SQL Server 2019، Host و خدمات بیرونی را ثبت می‌کند. نتیجهٔ آزمون واقعی مقصد و تأیید عملیات در [بستهٔ تسک ۳۰](handoff/backend-task-30-owner-input.md) ثبت می‌شود.

## انتشار، Migration و بررسی اولیه

از ریشهٔ checkout با SHA نامزد و SDK ثبت‌شده در `global.json` اجرا کنید. خروجی زیر شامل قراردادهای OpenAPI است. `script-database` اسکریپت idempotent هر ده مالک را به ترتیب وابستگی روی stdout می‌نویسد و برای تولید آن اتصال SQL باز نمی‌کند.

```powershell
$dotnet = 'C:\Program Files\dotnet\dotnet.exe'
& $dotnet restore InsuranceClaims.slnx --locked-mode
if ($LASTEXITCODE) { throw 'Restore failed' }
& $dotnet build InsuranceClaims.slnx -c Release --no-restore
if ($LASTEXITCODE) { throw 'Build failed' }
& $dotnet publish src/Web/InsuranceClaims.Host/InsuranceClaims.Host.csproj -c Release --no-restore -o artifacts/backend-task-30
if ($LASTEXITCODE) { throw 'Publish failed' }
& $dotnet artifacts/backend-task-30/InsuranceClaims.Host.dll script-database | Set-Content -Encoding UTF8 artifacts/backend-task-30-schema.sql
if ($LASTEXITCODE) { throw 'Migration script generation failed' }
Get-FileHash artifacts/backend-task-30-schema.sql -Algorithm SHA256
```

1. بهره‌بردار پیش از اعمال، SHA نسخه و SHA256 اسکریپت، مقصد و `compatibility_level = 150`، فضای DB/Log، مجوز حساب Migration، تاریخچهٔ هر مالک و پشتیبان سازگار را ثبت کند. ترتیب خروجی `Iam → Org → Cfg → Case → Asm → Doc → Clm → Aud → Ops → Ntf` است.
2. اسکریپت حجیم است و Migrationها می‌توانند بین مالک‌ها Commit شوند. در کپی ایزوله، نسخهٔ پایه را به نسخهٔ نامزد ارتقا دهید و اجرای مجدد همان فایل و هم‌خوانی ده History را بررسی کنید. ابزار اجرا باید `GO` را پردازش کند و با اولین خطای SQL متوقف شود. برای نمونه، در حساب مجاز و روی `InsuranceClaims_Test` از `sqlcmd -S 'lpc:localhost\SQLSERVER2019' -d InsuranceClaims_Test -E -N -b -i artifacts/backend-task-30-schema.sql` استفاده کنید. اگر `sqlcmd` در آن حساب در دسترس است، کلید `-N` را با نسخهٔ نصب‌شده و Encryption مقصد تطبیق دهید و اعتماد به گواهی را بررسی کنید.
3. Host در Startup Migration اجرا نمی‌کند. فرمان `migrate-database` تعاملی و مختص Development است. در مقصد، حساب اجرای برنامه جدا و بدون دسترسی DDL باشد. تأیید انتشار بعد از بررسی schema، Smoke و مرور شواهد M7 انجام می‌شود. در شکست میانی ترافیک و Worker را بسته نگه دارید، تاریخچه و اثر هر مالک را تطبیق دهید و با DBA دربارهٔ تکمیل به جلو یا Restore سازگار تصمیم بگیرید.

## تنظیمات مقصد و امنیت

| کلید محیطی | کاربرد |
|---|---|
| `ConnectionStrings__InsuranceClaims` | SQL مقصد با Windows auth و حداقل حق، Encryption و اعتبارسنجی گواهی. |
| `Authentication__OtpKey`، `Identity__PhoneProtectionKey` | کلیدهای Base64 مستقل، حداقل ۳۲ بایت. نگهداری، چرخش و بازیابی توسط مسئول کلید. کلید حفاظت شمارهٔ دادهٔ موجود را در استقرار مجدد جایگزین نکنید. |
| `Authentication__UseDevelopmentOtpSink`، `Authentication__UseDevConsoleOtp`، `Authentication__UseDevTestCaptcha`، `Files__UseDevLocalStore`، `Files__UseDevScanner` | در محیط‌های غیر Development حذف یا `false`. روشن بودن جانشین Development باعث رد Startup می‌شود. |
| `Neshan__Enabled`، `Neshan__SearchApiKey`، `Neshan__ReverseApiKey`، `Neshan__RequestsPerDay` | فعال‌سازی صریح پس از شواهد Q-035، دو کلید سرور و سقف مثبت هر پردازه. سقف سخت مشترک و بدون اضافه‌بها باید در حساب Vendor نیز احراز شود. |
| `Providers__Kavenegar__Enabled`، `ApiKey`، `OtpTemplate`، `SenderLine`، `TimeoutSeconds` | جای تنظیم ارسال پیامک که تیم سرور می‌نویسد. پیش‌فرض خاموش و خالی. روشن‌کردن پیش از ثبت کد در `KavenegarSenders.Register` باعث رد Startup می‌شود. `ApiKey` راز است. جزئیات در `SERVER_TEAM_HANDOFF.md`. |
| `Providers__Captcha__*` | اختیاری. بدون آن CAPTCHA داخلی ([ADR-261](adr/ADR-261-built-in-captcha.md)) روشن است و تنظیمی ندارد. پرسش‌های باز در حافظهٔ یک فرایند است، پس یک نمونه یا نشست چسبنده لازم است. |
| `Outbox__DispatchEnabled` | انتخاب اجرای Worker. قبل از فعال‌سازی باید مسیر مصرف مجاز، ثبت DI و شاهد آزمون همان مسیر وجود داشته باشد. |
| `TenantRouting__SharedHosts`، `TenantRouting__PathBase` | میزبان‌های دقیق مشترک با جداکنندهٔ `;` و مسیر نصب مانند `/insuranceclaims`. مسیر و `Host` را در درخواست Health و Smoke حفظ کنید. |
| `TenantRouting__ProxyHost`، `TenantRouting__TrustedProxies__0` و اندیس‌های بعدی | زوج میزبان Backend پروکسی و IPهای دقیق مورد اعتماد. `ForwardedHeaders_Enabled` خودکار خاموش باشد. در Edge، ورودی Forwarding کاربر را حذف و Host/Proto و `X-Forwarded-For` را از اتصال تأییدشده تنظیم کنید. سقف ورود بر اساس نخستین نشانی از راست که پراکسی مورد اعتماد نیست حساب می‌شود و بدون این هدر برای همه مشترک است. |

رازها را به حساب سرویس از secret store تزریق کنید. برای TLS، مسیر مستقیم یا پروکسی مطابق ADR-257، گواهی معتبر و تمدید، HTTPS و در Edge پس از آزمون HTTPS، HSTS متناسب با دامنه را تنظیم و اندازه‌گیری کنید. دسترسی مستقیم شبکه به Backend پشت پروکسی را محدود کنید. کلیدهای ASP.NET Core Data Protection و کلیدهای کاربردی هر محیط را با ACL و محافظت at-rest، نسخهٔ بازیابی و مسئول مشخص اداره کنید. انتخاب مقصد Key Ring مشترک/قابل‌بازیابی و اثبات رفتار چند Host در انتظار مسئول استقرار است. [ADR-257](adr/ADR-257-tenant-domains.md)

با `manage-tenant-domain` روی نصب مقصد و حساب تعاملی عضو `InsuranceClaims Deployment Administrators`، دامنه را ابتدا غیرفعال ثبت و نسخه را inspect کنید. پس از شاهد DNS، TLS و مسیریابی، از جریان فعال‌سازی مصوب همان نسخه استفاده کنید. برای Smoke دو میزبان یا دو مسیر واقعی، دامنهٔ درست/ناشناخته، پیشوند درست/غلط، Cookie/CSRF، منابع استاتیک و قطع دسترسی بعد از غیرفعال‌سازی را بررسی کنید. [راهنمای ADR-257](adr/ADR-257-tenant-domains.md)

## سلامت، پایش و Outbox

- `GET /health/live` فقط پاسخ پردازه را می‌سنجد و `200 Healthy` دارد. `GET /health/ready` مرجع نشست SQL را به‌صورت read-only با مهلت سه‌ثانیه‌ای می‌سنجد. `503 Unhealthy` یعنی بررسی اصلی شکست خورده است. `200 Degraded` یعنی بررسی DB عبور کرده و بخشی از پیکربندی کلید یا Provider آماده نیست. `200 Healthy` نتیجهٔ همان Probe است. هر دو پاسخ بدون Cache هستند. روی میزبان مشترک برای Probe از ترافیک و شبکهٔ پایش استفاده کنید، چون مسیریابی دامنهٔ اختصاصی خودش به DB وابسته است. موفقیت تراکنش واقعی Provider را با آزمون محیط مقصد بسنجید. [Health checks در ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks?view=aspnetcore-10.0)
- خروجی کنسول JSON با زمان UTC است. Windows Event Log به‌صورت پیش‌فرض خاموش است تا نیاز به دسترسی نوشتن در حساب سرویس نداشته باشد. دستهٔ `InsuranceClaims.Host.Security.SafeApiExceptionHandler` طبقهٔ خطا، Status و TraceId و `InsuranceClaims.Host.Messaging.OutboxDispatchWorker` شمار ارسال/نامعلوم و زمان batch فعال را ثبت می‌کند. جمع‌آوری لاگ، TLS تبادل، محدودیت دسترسی و زمان نگهداری در مقصد را مشخص کنید. Query string، headers، body، SQL تشخیصی حساس، جزئیات exception و نشانی/OTP/کلید را در Edge، exporter یا log sink فعال نکنید. با دادهٔ ساختگی، نام کاربری، شماره، OTP، مختصات و محتوای فایل را در لاگ، Trace و داشبورد بررسی کنید.
- بدون مسیر تحویل، رخدادها `Pending` می‌مانند. مصرف داخلی با تراکنش و شاهد یکتا انجام می‌شود و تلاش ناموفق پس از برگشت تراکنش ۳۰ ثانیه عقب می‌افتد. Worker در اجرای فعال هر ۱۵ ثانیه حداکثر ۱۰۰ ردیف واجد شرایط را برمی‌دارد. مهلت Publisher بیرونی ۱۵ ثانیه است و Adapter باید CancellationToken را در I/O رعایت کند. برای شکست یا قطع پس از تصاحب، `Unknown` را با شاهد Vendor و مرجع عملیات تطبیق دهید. تا احراز نتیجه، ردیف در همان وضعیت می‌ماند. Replay وابسته به شاهد، حق جاری، دلیل و Audit است و مسیر اجرایی آن در بخش E بستهٔ مالک مشخص شده است.
- مانیتور بهره‌بردار با حساب فقط‌خواندنی، شمار `Pending` و `Unknown` و قدیمی‌ترین زمان را بدون بار رخداد پایش کند. آستانه و مقصد هشدار در D-03 با بهره‌بردار تعیین می‌شود.

```sql
SELECT DispatchState, COUNT_BIG(*) AS EventCount, MIN(CreatedAt) AS OldestUtc
FROM dbo.Ops_OutboxEvent
WHERE DispatchState IN ('Pending', 'Unknown')
GROUP BY DispatchState;
```

## Backup، Restore و شاهد M7

1. برای DB، فایل‌های خصوصی و نسخ قرنطینه، مانیفست و کلیدهای کاربردی و Key Ring نقطهٔ سازگار تعریف کنید. برش را با توقف کنترل‌شدهٔ نویسندگان و Worker یا Snapshot سازگار مورد تأیید DBA بگیرید. شناسهٔ پشتیبان و DB/Log chain و نقطه UTC، نسخهٔ دقیق فایل/قلم و مرجع کلید، SHA و مسئول تأیید را در مانیفست محافظت‌شده ثبت کنید. برای DB از Backup با `CHECKSUM` و طبق RPO هدف از Recovery Model/Log chain مصوب DBA استفاده کنید. نسخه، رمزگذاری، دسترسی، نگهداری، پاک‌سازی و Legal Hold به Q-057 وابسته‌اند.
2. DBA از `RESTORE VERIFYONLY ... WITH CHECKSUM` برای رسانه و سپس Restore واقعی در DB/Storage ایزوله با نام و فایل‌های جدید استفاده کند. برای PITR، زنجیرهٔ معتبر و `STOPAT` را طبق طرح DBA اعمال کنید. ارتباط‌های خروجی محیط تمرین، فایل اصلی و Worker مقصد در این مرحله بسته بمانند. کلید از مرجع محافظت‌شده و نسخهٔ ثبت‌شده بازیابی شود. [راهنمای RESTORE VERIFYONLY در SQL Server](https://learn.microsoft.com/en-us/sql/t-sql/statements/restore-statements-verifyonly-transact-sql?view=sql-server-ver17)
3. با دو Tenant آزمایشی وارسی کنید نسخهٔ فایل و شاهد اسکن درست است، نسخهٔ ارجاع/پرداخت/خاتمه سازگار است، Audit فقط‌افزودنی و مرجع رویداد آن قابل تطبیق است، حق یا نشست لغوشده دوباره معتبر نمی‌شود، و Receipt و Outbox اثر یا اعلان تکراری نمی‌سازند. اثر مالی و `Unknown` پس از نقطه بازیابی با شاهد مستقل رسیدگی شوند. خروجی آزمون حق، رقابت، دوام Audit/Outbox، زمان بازیابی و آخرین نقطهٔ سالم را ثبت و با امضای بهره‌بردار، امنیت و متولی داده نگه دارید. فرض پایلوت RTO چهار ساعت و RPO یک ساعت است و مقدار عملیاتی به شاهد اندازه‌گیری و تأیید Q-036 نیاز دارد. [رویهٔ بازیابی و تداوم](20-CONSISTENCY_INTEGRATION_RELIABILITY.md#پشتیبان-restore-و-تداوم)
4. بازگشایی فقط بعد از تطبیق دامنهٔ متأثر و ثبت رأی DBA/عملیات انجام شود. وضعیت پذیرش M7 تا ثبت SQL واقعی، آزمون مقصد و تمرین مستقل Restore در بخش D باز است. [ردیابی M7 و AC-089](tasks/TASK-025-TRACEABILITY.md)
