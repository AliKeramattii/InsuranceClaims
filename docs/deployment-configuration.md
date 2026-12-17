# استقرار و بازیابی Backend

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
| `Outbox__DispatchEnabled` | انتخاب اجرای Worker. قبل از فعال‌سازی باید مسیر مصرف مجاز، ثبت DI و شاهد آزمون همان مسیر وجود داشته باشد. |
| `TenantRouting__SharedHosts`، `TenantRouting__PathBase` | میزبان‌های دقیق مشترک با جداکنندهٔ `;` و مسیر نصب مانند `/insuranceclaims`. مسیر و `Host` را در درخواست Health و Smoke حفظ کنید. |
| `TenantRouting__ProxyHost`، `TenantRouting__TrustedProxies__0` و اندیس‌های بعدی | زوج میزبان Backend پروکسی و IPهای دقیق مورد اعتماد. `ForwardedHeaders_Enabled` خودکار خاموش باشد. در Edge، ورودی Forwarding کاربر را حذف و Host/Proto را از اتصال تأییدشده تنظیم کنید. |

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
