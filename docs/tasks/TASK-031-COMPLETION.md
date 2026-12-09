# گزارش تحویل TASK-031 — راه‌اندازی InsuranceClaims

**نتیجهٔ اجرا:** COMPLETE · ۲۰۲۶-۱۲-۰۹، تهران  
**تأیید انسانی:** پذیرفته‌شده توسط مالک محصول در ADR-245

## وضعیت پذیرش پنج فعالیت Phase 05

| فعالیت | وزن فاز | شاهد پذیرش | وضعیت اجرا |
| --- | ---: | --- | --- |
| آماده‌سازی Git و محیط توسعه | ۲۰٪ | شاهد Checkpoint در ADR-235، Git و RTK، SDK `10.0.403` و Runtime `10.0.15`، مرورگر و نمایهٔ MCP ثبت‌اند. نصب، نسخه و حق استفادهٔ SQL احراز شدند. مالک اتصال با حساب محدود و مجوزهای مؤثر هر دو کاتالوگ مستقل را با شناسه‌های ۷ و ۸ احراز کرد. | پذیرفته شد |
| ایجاد ساختار پروژه ‎.NET 10 | ۳۰٪ | Solution با سه پروژهٔ `net10.0`، SDK ثابت، مرز Host/Client و ماژول‌ها، تنظیمات نمونهٔ فاقد راز و سه Lock File ثبت‌اند. Restore نو و قفل‌شده موفق بودند. Build Release با کد ۰، صفر هشدار و صفر خطا پایان یافت. | پذیرفته شد |
| ساختار Client و انتشار مشترک با Host | ۲۰٪ | پوستهٔ عمومی Static SSR و مسیر Interactive WASM با `prerender: false` ثبت‌اند. Publish موفق بود. Chrome در Build و Publish دارایی‌ها را از همان مبدأ گرفت و پس از کلیک `browser-wasm` را ثبت کرد. | پذیرفته شد |
| استانداردهای کدنویسی و آزمون | ۲۰٪ | استانداردها، DTO، REST/OpenAPI، Problem Details و تفکیک آزمون‌ها مستندند. xUnit v3/MTP چهار آزمون با ورودی ساختگی کشف کرد. اجرای کامل و فیلتر کلاس هرکدام ۴ از ۴ موفق بودند. | پذیرفته شد |
| اجرای موفق اولیه | ۱۰٪ | Host خروجی‌های Build و Publish را روی loopback اجرا کرد. صفحهٔ عمومی، مسیر Setup، API، سند OpenAPI و ۴۰۴ API وارسی شدند. تعامل واقعی Client در هر دو خروجی موفق بود. | پذیرفته شد |

طبق اعلام مالک، معمار هر پنج فعالیت را قابل پذیرش ارزیابی کرد. مالک در ADR-245 تحویل تجمیعی و در ADR-246 هر پنج فعالیت وزنی را پذیرفت. Phase 05 در ADR-247 با **۱۰۰٪** بسته شد. کل پروژه **۳۰٫۰۰٪** و چک‌لیست **۲۵ از ۵۰** است. شواهد موفق Restore، Build، Publish، xUnit و مرورگر از اجراهای قبلی‌اند. [معیارهای S1](TASK-031.md) · [شواهد اجرای موفق](#ادامه-طبق-adr-244) · [گزارش خاتمه](PHASE-05-CLOSURE.md)

### وارسی SQL پس از آماده‌سازی مالک

**شاهد نهایی پذیرفته‌شدهٔ مالک.** وارسی دستی در نشست Windows با `IC_Developer` و نگاشت `InsuranceClaims_Developer` روی SQL Server 2019 Standard نسخهٔ `15.0.2000.5` با Windows Authentication (`NTLM`) موفق شد.

| کاتالوگ | DatabaseId | PeerDatabaseId | وضعیت | Compatibility Level | ExitCode |
| --- | ---: | ---: | --- | ---: | ---: |
| `InsuranceClaims_Dev` | ۷ | ۸ | `ONLINE` | ۱۵۰ | ۰ |
| `InsuranceClaims_Test` | ۸ | ۷ | `ONLINE` | ۱۵۰ | ۰ |

در هر دو کاتالوگ `MigrationPermissionsVerified=1` و مقادیر `IsSysadmin`، `IsDbOwner`، `HasControlServer`، `DatabaseChaining`، `IsTrustworthy`، `OtherVisibleUserDbAccess` و `InstanceChaining` برابر ۰ بودند. شناسه‌های متمایز و متقابل، تنظیمات کاتالوگ‌ها و کنترل Instance، شواهد استقلال Dev/Test هستند.

مالک `VIEW DEFINITION` را در سطح Database لغو و روی Schema `dbo` اعطا کرد. اسکریپت آماده‌سازی نیز برای حساب `InsuranceClaims_Developer` همین محدوده را اعمال می‌کند و بازبینی نحو T-SQL 150 انجام شد. شاهد اجرای عملی از وارسی دستی مالک پس از اصلاح مجوز است. گیت احراز اتصال مستقیم Codex با `IC_Developer` پیش از عملیات وابسته Backend برقرار است. [آماده‌سازی SQL](../../scripts/sql/Prepare-InsuranceClaimsDevelopment.sql) · [گزارش خاتمه](PHASE-05-CLOSURE.md)

**سابقهٔ اجرای وارسی**

- **شاهد پیشین مالک محصول در نشست Windows.** `InsuranceClaims_Dev` و `InsuranceClaims_Test` روی Instance محلی `SQLSERVER2019` ایجاد شدند و هر دو `ONLINE` با Compatibility Level 150 بودند. اتصال رمزنگاری‌شده به `InsuranceClaims_Test` با `IC_Developer` و کاربر دیتابیس `InsuranceClaims_Developer` موفق بود. `DatabaseId=8`، `SysAdmin=0`، `DbOwner=0`، `ControlServer=0`، `Ownership Chaining=False` و `Trustworthy=False` گزارش شدند. مجوزهای مؤثر `CREATE TABLE`، `ALTER`، `SELECT`، `INSERT`، `UPDATE`، `DELETE`، `REFERENCES` و `VIEW DEFINITION` احراز شدند.
- **تلاش واقعی Dev و اصلاح نوع داده.** مالک گزارش کرد اجرای Dev با `IC_Developer` به موتور رسید و با `Msg 257, Level 16, State 3, Line 3` و `ExitCode=1` متوقف شد. `SERVERPROPERTY('ComputerNamePhysicalNetBIOS')` قبل از `CONCAT` به `nvarchar(128)` و `sys.configurations.value_in_use` در شرط ownership chaining به `int` تبدیل شدند. وارسی منبع، تبدیل صریح هر ده فراخوانی `SERVERPROPERTY` و `CONNECTIONPROPERTY` را تأیید کرد. بازگردانی آزمایشی فقط همین دو تغییر در حافظه، SHA-256 نسخهٔ پیش از اصلاح را بازتولید کرد. در نتیجه همهٔ کنترل‌های هویت، مجوز مؤثر و استقلال دو کاتالوگ در منبع محفوظ‌اند. [نوع `sql_variant`](https://learn.microsoft.com/en-us/sql/t-sql/data-types/sql-variant-transact-sql) · [اسکریپت وارسی](../../scripts/sql/Verify-InsuranceClaimsDevelopment.sql)
- **تلاش واقعی Dev پس از اصلاح.** مالک موفقیت مسیر ورودی و Authentication و عبور از مشکل `sql_variant` را گزارش کرد. اجرای بعدی با `Msg 51103, Level 16, State 1, Line 78` و `ExitCode=1` متوقف شد. رسیدن به این شرط در نسخهٔ اجراشده، عبور از کنترل موتور ۱۵ و Compatibility 150، هویت و نقش‌های مدیریتی، وضعیت و تفکیک دو کاتالوگ و خاموش بودن ownership chaining در Instance را نشان می‌دهد. شرط مجوز موجود، چهار علت را در یک خطا جمع می‌کرد. نسخهٔ تشخیصی هر شرط را جداگانه محاسبه و پیش از `THROW` گزارش می‌کند. نحو ScriptDom 150 تأیید شد و تطبیق SHA-256 با نسخهٔ قبل نشان داد تغییر SQL به بلوک `51103` محدود است.
- **شاهد مستقل Codex.** فعال بودن حساب Windows اختصاصی احراز شد. فرایند معمول `CodexSandboxOffline` است و تلاش پیشین ODBC با `-E -N` و `lpc:localhost\SQLSERVER2019` پیش از Session با خطای Schannel متوقف شد. اجرای بازبینی‌شده با حساب عادی مالک انجام می‌شود. در وارسی فقط‌خواندنی مالکیت فرایندها، یک PowerShell با هویت `IC_Developer` فعال و SSMS باز متعلق به هویت دیگری بود. خودکارسازی فرمان‌ها در PowerShell طبق مهارت Computer Use در دسترس نیست. اتصال مستقیم Codex با حساب اختصاصی **NOT VERIFIED** است. [راهنمای اجرای محلی از Codex](../PROJECT_SETUP.md#اتصال-sql-محلی)

| شرط `51103` | آزمون و تعبیر خروجی |
| --- | --- |
| `DatabaseRoleToken` | نقش‌های موجود در توکن کاربر از `sys.user_token` بررسی می‌شوند. نام، نوع و کاربرد توکن برای هر نقش غیر از `public` گزارش می‌شود. [توکن کاربر](https://learn.microsoft.com/en-us/sql/relational-databases/system-catalog-views/sys-user-token-transact-sql?view=sql-server-ver15) |
| `DatabasePermissionAllowlist` | `sys.fn_my_permissions` مجوزهای مؤثر در سطح DATABASE را با فهرست مجاز تطبیق می‌دهد و نام هر مجوز اضافه را گزارش می‌کند. این سطح با مجوز محدود به `dbo` تفاوت دارد. [مجوزهای مؤثر](https://learn.microsoft.com/en-us/sql/relational-databases/system-functions/sys-fn-my-permissions-transact-sql?view=sql-server-ver15) |
| `DatabaseCreateTable` | `CREATE TABLE` در سطح DATABASE لازم است. مقدار خام `HAS_PERMS_BY_NAME` در خروجی می‌آید. ساخت جدول در `dbo` همچنین به `ALTER` روی همان Schema نیاز دارد. [ساخت جدول](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-table-transact-sql?view=sql-server-ver15#permissions) |
| `DboSchemaPermissions` | `ALTER`، `SELECT`، `INSERT`، `UPDATE`، `DELETE`، `REFERENCES` و `VIEW DEFINITION` جداگانه در سطح SCHEMA ارزیابی می‌شوند. `ALTER` در سطح جدول برای ایندکس و `REFERENCES` در سطح جدول مقصد برای کلید خارجی لازم‌اند و می‌توانند از Schema به ارث برسند. اگر جدول تاریخچه قابل مشاهده باشد، مجوزهای مؤثر `SELECT`، `INSERT` و `DELETE` روی خود آن به عنوان شاهد تشخیصی گزارش می‌شوند. `DENY` در سطح شیء می‌تواند دسترسی ارثی را محدود کند. [سلسله‌مراتب Schema](https://learn.microsoft.com/en-us/sql/t-sql/statements/grant-schema-permissions-transact-sql?view=sql-server-ver15) · [ایجاد ایندکس](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-index-transact-sql?view=sql-server-ver15#permissions) · [مجوزهای شیء](https://learn.microsoft.com/en-us/sql/t-sql/statements/deny-object-permissions-transact-sql?view=sql-server-ver15) |

## وضعیت امنیت و گیت‌های استفادهٔ وابسته

| موضوع | شاهد ۲۰۲۶-۱۲-۰۶ | موعد پیگیری |
| --- | --- | --- |
| سرویس SQL Server | Registry نمونه `SQLSERVER2019` نسخهٔ Standard `15.0.2000.5` را تأیید کرد. Microsoft این Build را RTM می‌داند. آخرین موارد جدول رسمی در زمان وارسی، GDR `15.0.2210.4` (`KB5132751`) و CU32 + GDR `15.0.4510.2` (`KB5132745`)، هر دو منتشرشده در ۲۰۲۶-۱۱-۱۰، هستند. پشتیبانی تمدیدشدهٔ محصول طبق Lifecycle تا ۲۰۳۰-۰۱-۰۹ است. | Patch نصب‌شده برای S6 احراز شده و به‌روز نیست. تصمیم شاخهٔ سرویس‌دهی و اعمال Patch با مالک Instance است و پیش از آزمون موتور/Provider وابسته در Phase 06 بررسی می‌شود. شاهد جفت EF/SqlClient، Isolation و دادهٔ ساختگی طبق K29-13 برقرار است. [فهرست نسخه‌ها](https://support.microsoft.com/en-us/servicing/sql/sql-server-2019/kb4518398-build-versions) · [پشتیبانی محصول](https://learn.microsoft.com/en-us/lifecycle/products/sql-server-2019) |
| گواهی توسعهٔ HTTPS | `dotnet dev-certs https --check` و `--check --trust` در Sandbox هر دو ۶ و «گواهی معتبر یافت نشد» دادند. هر دو در اجرای بازبینی‌شده با حساب عادی مالک کد ۰ دادند. این شاهد وضعیت حساب اختصاصی و منشأ گواهی رخداد ADR-242 را تعیین نمی‌کند. | Smoke HTTP روی loopback احراز شده است. گواهی ASP.NET Core را پیش از اجرای وابسته به HTTPS با هویت واقعی Host وارسی کن. انتخاب و اعتماد گواهی تابع تنظیمات مصوب است. [مستندات dev-certs](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-dev-certs) · [ADR-242](../11-DECISIONS.md#adr-242--ثبت-رخداد-گواهی-توسعه-در-task-031) |
| پوشش Razor در MCP | Watcher فعال و محدود به همین مخزن است. `Routes.razor` پوشش جزئی دارد. `App.razor`، `Home.razor`، `_Imports.razor` در Host و `RuntimeCheck.razor` در Client پوشش قابل اتکا ندارند. هر پنج فایل و محدوده‌های پوشش ناقص وارسی SQL مستقیم خوانده شدند. | خواندن مستقیم منبع در تغییرات Razor و SQL ادامه دارد. شواهد قبلی Build و تعامل Chrome همچنان مبنای پذیرش اجرای Client هستند. [سوابق نمایه](TASK-031-CODEX-RECOVERY.md#مسیر-وارسیشده-طبق-adr-244) |

M7 و هشت مسیر آزمون خط مبنا **NOT EVALUATED** باقی‌اند. گیت‌های ادغام، حقوق، امنیت، کیفیت PDF، عملیات و انتشار در موعد مصوب خود بررسی می‌شوند. [خط مبنای فناوری](../30-TECHNOLOGY_BASELINE.md) · [گیت‌های کار وابسته](PHASE-04-CLOSURE.md#شرایط-شروع-phase-05-و-احرازهای-project-setup)

## Manifest پیش از پذیرش Phase 05

| دامنه | فایل‌های نامزد |
| --- | --- |
| Solution و پیکربندی | `.editorconfig`، `.gitignore`، `InsuranceClaims.slnx`، `global.json`، `NuGet.Config` |
| پروژه‌ها و آزمون | فایل‌های منبع، پیکربندی، دارایی‌ها و سه Lock File زیر `src/Web/InsuranceClaims.Host`، `src/Web/InsuranceClaims.Client` و `tests/InsuranceClaims.Setup.Tests` |
| راه‌اندازی محلی و وابستگی‌ها | `docs/PROJECT_SETUP.md`، `docs/dependencies/NOTICE.md`، `docs/dependencies/TASK-031.cdx.json`، `scripts/sql/Prepare-InsuranceClaimsDevelopment.sql`، `scripts/sql/Verify-InsuranceClaimsDevelopment.sql` |
| شرح، شواهد و سوابق TASK-031 | `docs/tasks/TASK-031.md`، `docs/tasks/TASK-031-COMPLETION.md`، `docs/tasks/TASK-031-CODEX-RECOVERY.md`، `docs/tasks/TASK-031-SQL-SETUP.md` |
| حاکمیت و وضعیت فاز در اسناد مشترک | تغییرات مرتبط در `AGENTS.md`، `PLAN.md`، `CHECKLIST.md`، `CONTEXT.md`، `HANDOFF.md`، `PROGRESS.md`، `docs/AGENT_WORKFLOW.md`، `docs/10-OPEN_QUESTIONS.md` و ADR-235 تا ADR-244 در `docs/11-DECISIONS.md` |

Snapshot محلی `.setup/logs/checkpoint-manifest-phase05.json` سابقهٔ ۴۲ فایل پیش از پذیرش است. دامنه و Snapshot نهایی، شامل گزارش خاتمه و وضعیت مصوب چک‌لیست، در گزارش خاتمه معرفی شده‌اند. [Manifest نهایی Checkpoint](PHASE-05-CLOSURE.md#manifest-نهایی-checkpoint)

بخش‌های بعد سوابق اجرا را حفظ می‌کنند.

## ادامه طبق ADR-244

| معیار S1 | شاهد ۲۰۲۶-۱۲-۰۶، تهران | وضعیت اجرا |
| --- | --- | --- |
| Git و محیط توسعه | Git غیرمخرب، RTK `0.44.2`، SDK `10.0.403` و نمایه MCP وارسی شدند. اتصال SQL 2019 Standard با `-E -N` روی Shared Memory برقرار شد. حساب موجود `sysadmin` بود و دسترسی کمینه و دو DB مستقل احراز نشدند. | جزئی |
| ساختار ‎.NET | Restore نو و Restore قفل‌شده هر سه پروژه با کد ۰ انجام شدند. Build Release کد ۰، صفر هشدار و صفر خطا داشت. نسخه‌های مستقیم و سه Lock File تثبیت شدند. | احراز شد |
| Client و انتشار مشترک | Publish کد ۰ داشت. Chrome Headless پس از کلیک روی دکمه، در Build و Publish وضعیت `browser-wasm` را ثبت کرد. HTML اولیه مؤلفه تعاملی نداشت و به‌ترتیب ۲۰۰ و ۳۳ پاسخ ۲۰۰ WASM از همان مبدأ مشاهده شد. | احراز شد |
| استانداردها و آزمون | قرارداد OpenAPI، پاسخ API و Problem Details در هر دو اجرا بررسی شدند. xUnit v3/MTP چهار مورد کشف کرد و اجرای کامل و فیلتر کلاس هرکدام ۴ موفق از ۴ داشتند. | احراز شد |
| اجرای اولیه | Host هر دو خروجی را روی loopback اجرا کرد. صفحه عمومی، مسیر Setup، API، سند OpenAPI و ۴۰۴ API وارسی شدند. | احراز شد |

**زنجیره تأمین.** اعتبارسنجی برخط امضا برای ۴۷ آرشیو با کد ۰ و بدون هشدار انجام شد. گراف قفل‌شده و منبع، نسخه و هش بسته‌ها وارسی شدند. NuGet Audit روی وابستگی‌های مستقیم و انتقالی در ۲۰۲۶-۱۲-۰۶ مورد منطبق گزارش نکرد. بسته ضمنی WASM `10.0.14` جدا با داده رسمی تطبیق داده شد. هشدار شاخه ۱۰ نسخه‌های `10.0.0` تا پیش از `10.0.14` را پوشش می‌دهد. آخرین برگهٔ به‌روزرسانی داده در `2026-12-06T05:44:42Z` ثبت شده بود. [صورت مواد نرم‌افزاری و NOTICE](../dependencies/NOTICE.md) · [هشدار Runtime](https://github.com/advisories/GHSA-p3jp-9v83-76w9)

**رخداد و بازیابی.** در فراخوانی اولیهٔ `dotnet sln list`، SDK برای حساب Sandbox نصب گواهی توسعه HTTPS و ناموفق بودن افزودن PATH را گزارش کرد. اثر ذخیره‌سازی و اعتماد گواهی احراز نشد. در فرمان‌های بعد تولید خودکار گواهی، Telemetry و افزودن PATH غیرفعال شدند. آزمون اولیهٔ Host در Sandbox به خطای DPAPI/Event Log و HTTP 500 رسید و آزمون رسمی بازبینی‌شده با همان باینری موفق شد. `dotnet test -- --help` روی SDK ثابت با FailFast متوقف شد. Help باینری و سپس اجرای فیلتر از رابط `dotnet test` موفق بودند. [بازیابی محیط](TASK-031-CODEX-RECOVERY.md#مسیر-وارسیشده-طبق-adr-244)

**مانع تحویل.** آماده‌سازی و وارسی `InsuranceClaims_Dev` و `InsuranceClaims_Test` با Compatibility Level 150 به حساب مجاز بدون `sysadmin` وابسته است. دسترسی مشاهده‌شده فقط برای تشخیص خواندنی هویت و نقش به کار رفت. وضعیت رسمی در انتظار احراز SQL و پذیرش مالک است. Phase 05 برابر **۰٪**، پروژه **۲۸٫۰۰٪** و چک‌لیست **۲۰ از ۵۰** است.

### آماده‌سازی حساب اختصاصی SQL

در بررسی هدفمند `Get-LocalUser`، حساب‌های محلی `IC_Developer` و `InsuranceClaims_Developer` یافت نشدند. سرویس `SQLSERVER2019` در حال اجرا بود. هویت SQL که پیش‌تر با اتصال معتبر احراز شده بود عضو `sysadmin` است. وجود Login هم‌نام روی Instance و نقش مؤثر حساب اختصاصی در انتظار اجرای پیش‌نمایش و وارسی واقعی‌اند.

طرح آماده‌سازی از Windows Authentication، یک Login اختصاصی و مجوز محدود در دو دیتابیس استفاده می‌کند. نحو پیش‌نمایش، آماده‌سازی، وارسی و شش Batch پویای T-SQL با ScriptDom نسخهٔ ۱۵۰ و چهار بلوک PowerShell با Parser محلی تأیید شد. ایجاد Login و DB، Compatibility Level، و دسترسی مؤثر در موتور پس از اقدام مدیر SQL و اجرای اسکریپت وارسی از نشست واقعی حساب اختصاصی قابل ثبت‌اند. شواهد موفق قبلی برای NuGet، Build، Publish، xUnit و مرورگر در همین گزارش معتبرند. [دستورهای آمادهٔ اجرا](TASK-031-SQL-SETUP.md)

بخش‌های بعد سوابق تلاش‌های پیش از ADR-244 را نگه می‌دارند.

## ترمیم محیط Codex

**۲۰۲۶-۱۲-۰۶، تهران.** هویت Sandbox و اثر PATH احراز شدند. مانع مستقیم NuGet با کد `10013` و مانع Schannel از آزمون مستقل SQL با `0x8009030E` تقویت شدند. تغییر اعمال‌شده، انتقال Audit به Service Index رسمی ممیزی همراه با پشتیبان قابل بازگشت است. Restore، اتصال SQL و نمایهٔ مجاز MCP همچنان بازند. نتیجهٔ اجرای Task و ارقام رسمی ثابت‌اند. [شواهد، اقدامات مالک و بازگشت](TASK-031-CODEX-RECOVERY.md)

در بررسی تکمیلی، `:workspace` با شبکهٔ خاموش و قانون خروجی Offline به‌عنوان منشأ اجرایی انسداد احراز شدند. MXC در نشست فعلی هنگام ساخت محیط ایزوله `0x80070002` داد. MCP متصل و بدون نمایه است و Pipeline نسخهٔ ۰٫۱۲٫۱ برای نمایه‌سازی به Git وابسته است. اصلاحات این بررسی به راهنمای پروژه و سوابق تحویل محدود شدند. [منشأ سیاست و اقدامات مالک](TASK-031-CODEX-RECOVERY.md#منشأ-محدودیت-شبکه)

## ادامه پس از S5 و S6

**۲۰۲۶-۱۲-۰۶، تهران.** مصوبات S5 و S6 و حدود MCP در ADR-238 تا ADR-240 ثبت شدند. اسناد راهبری در این نوبت به ترتیب مقرر و در PowerShell بدون Profile خوانده شدند. معیارها و وزن‌ها از S1 نافذند. [مصوبات](../11-DECISIONS.md#adr-238--مجوز-s5-برای-nuget-رسمی)

| فعالیت Phase 05 | وزن | شاهد این ادامه | وضعیت اجرا |
| --- | ---: | --- | --- |
| آماده‌سازی Git و محیط توسعه | ۲۰٪ | شاهد Git از گزارش مالک در ADR-235 است. SDK `10.0.403` و Runtime `10.0.15` در اجرای واقعی دیده شدند. سرویس SQL Server 2019 در حال اجراست. Registry برای `SQLSERVER2019`، Edition برابر `Standard Edition` و Version/Patch برابر `15.0.2000.5` و نصب LocalDB در نسخه‌های `15.0` و `17.0` را نشان داد. مالکیت، حقوق، مقصد مستقل و Compatibility واقعی DB همچنان احراز نشده‌اند. | PARTIAL |
| ساختار پروژه .NET 10 | ۳۰٪ | Solution و گراف ایستای ثبت‌شده برقرارند. Restore برای هر سه پروژه با کد ۱ و `NU1301` و Build Release با `--no-restore` و کد ۱ متوقف شد. | PARTIAL |
| ساختار Client و انتشار مشترک | ۲۰٪ | طرح Same-Origin و Interactive WASM موجود است. Publish، بارگیری دارایی‌ها، نبود prerender و پاسخ به کلیک مرورگر به Build موفق وابسته‌اند. | PARTIAL |
| استانداردها و آزمون | ۲۰٪ | API و OpenAPI در پروب مستقل وارسی شدند. بسته‌های xUnit/MTP دریافت نشدند. Discovery، فیلتر و اجرای واقعی xUnit ارزیابی نشدند. | PARTIAL |
| اجرای موفق اولیه | ۱۰٪ | Build پروب Kestrel بدون Restore کد ۰ داد. آزمون loopback روی Runtime `10.0.15` در ۸ از ۸ مورد موفق شد. اجرای کامل Solution به Restore موفق وابسته است. | FAIL |

**NuGet و گراف بسته‌ها.** `NuGet.Config` فقط `https://api.nuget.org/v3/index.json` را برای بسته و ممیزی تعریف می‌کند و `signatureValidationMode=require` دارد. اتصال مستقیم HTTPS در سطح سوکت رد شد. Restore با نسخه‌های نامزد `10.0.15` و `3.2.2` و ممیزی وابستگی‌های مستقیم و انتقالی، `NU1301` و هشدارهای `NU1900` و `NU1905` داد. هیچ بسته‌ای دریافت نشد. سه فایل Lock صفر وابستگی تولیدشده در همین تلاش به `.setup/logs` منتقل شدند. گراف، TFM داخلی، امضا، حقوق، NOTICE، SBOM، advisories و Restore قفل‌شدهٔ Solution احراز نشدند.

**شاهد HTTP.** درخواست‌های دو مسیر API/OpenAPI پاسخ ۲۰۰ با JSON دادند. چهار مسیر ناشناختهٔ API پاسخ ۴۰۴ با Problem Details و POST به مسیر شناخته‌شده پاسخ ۴۰۵ با Problem Details داد. `/apiary` پاسخ ۴۰۴ داد. نسخهٔ OpenAPI 3.1، مقدار `status=ready` و انطباق فیلد `status` با کد HTTP بررسی شدند. پروب پس از آزمون خاتمه یافت.

**SQL.** شناسایی با فرادادهٔ سرویس و Registry انجام شد. احراز Edition و Patch از Registry است. برای اثبات مالکیت، حقوق استفاده و استقلال مقصد، شاهد کافی در محدوده موجود نبود. هیچ اتصال SQL، Query یا ایجاد DB اجرا نشد.

**MCP.** `list_projects` موفق بود و صفر پروژه گزارش کرد. `index_status`، `check_index_coverage` برای سه مسیر Host/Client/Test، `search_graph` و `get_architecture` همگی نبود پروژهٔ نمایه‌شده را گزارش کردند. تازگی، پوشش، معماری و عملکرد جست‌وجو روی نماد واقعی احراز نشدند. کنترل مستندی برای محدودکردن `index_repository` به مسیرهای مجاز همراه با منع Git و خاموش‌بودن Watcher و Auto Update در interface نشست ارائه نشد. گزینهٔ همگام صرفاً اجرای پس‌زمینه را کنترل می‌کند. Index/Reindex انجام نشد.

**انحراف‌ها.** ADR-237 سابقهٔ پیشین را حفظ می‌کند. ADR-241 نبود تنظیم صریح NoProfile در فرمان‌های اولیهٔ نشست قبل و خواندن زودهنگام Context/Handoff را ثبت می‌کند. اجرای واقعی Profile در آن نشست احراز نشد. در این نوبت CLI در نخستین Restore از نصب خودکار گواهی HTTPS توسعه خبر داد. تولید گواهی و افزودن PATH در اجراهای بعدی غیرفعال شدند. محل ذخیره و Trust بررسی نشد و هیچ اقدام Trust یا پاک‌سازی انجام نشد. [ثبت انحراف‌ها](../11-DECISIONS.md#adr-241--ثبت-انحراف-نشست-پیشین-task-031)

**Manifest.** `.setup/logs/delivery-manifest-s5-s6.json` شامل مسیر، اندازه و SHA-256 فایل‌های تحویل، شواهد محلی و تطبیق خط‌مبناهاست. نتیجهٔ اجرای Task همچنان **PARTIAL DELIVERY / BLOCKED** و تأیید انسانی در انتظار است. Phase 05 **۰٪**، کل پروژه **۲۸٫۰۰٪** و چک‌لیست **۲۰ از ۵۰** است.

### بازآزمایی پیش‌نیازها · ۲۰۲۶-۱۲-۰۶

- **NuGet.** منبع یگانهٔ بسته و ممیزی و الزام امضا در `NuGet.Config` تأیید شدند. درخواست مستقیم HTTPS به `api.nuget.org` پیش از دریافت پاسخ HTTP با `SocketError.AccessDenied` و کد `10013` رد شد. اجرای Restore، Build، Publish، WASM Smoke و xUnit/MTP در این نوبت به موفقیت همین پیش‌شرط وابسته بود. شواهد Build پروب و ۸ بررسی HTTP از نوبت قبل‌اند.
- **SQL.** سرویس `SQLSERVER2019` فعال است. بررسی محدود Registry تأیید کرد Edition و Patch همان `Standard Edition` و `15.0.2000.5` هستند. LocalDB نسخه‌های ۱۵ و ۱۷ نصب است. در کلیدهای بررسی‌شده، نمونه‌ای با نام پروژه دیده نشد. مالکیت، حقوق و استقلال مقصد احراز نشدند و اتصال یا ایجاد DB انجام نشد.
- **حدود اجرا.** PowerShell با NoProfile اجرا شد. در این بازآزمایی SDK فراخوانی نشد و هیچ فرمان تولید یا Trust گواهی اجرا نشد. MCP طبق ابلاغ مالک اختیاری است و در مانع پذیرش فاز منظور نمی‌شود. شاهد بازآزمایی و هش تغییرات در `.setup/logs/delivery-manifest-task031-recheck.json` ثبت شده‌اند.

### اجرای مستقل SQL پس از مصوبه تکمیلی S6

- **مجوز و هویت مقصد.** مالک محصول مالکیت یا اختیار قانونی، حقوق توسعه و آزمون و غیرعملیاتی بودن `SQLSERVER2019` را تأیید کرد. سرویس در حال اجرا و ثبت Instance برابر `MSSQL15.SQLSERVER2019` است. فرادادهٔ نصب، `Standard Edition` و Version/Patch برابر `15.0.2000.5` را نشان داد. این شاهد از سرویس و Registry است. [ADR-243](../11-DECISIONS.md#adr-243--مصوبه-تکمیلی-s6-برای-پایگاههای-توسعه-و-آزمون)
- **اتصال و سطح دسترسی.** کلاینت .NET با Windows Integrated Authentication از Shared Memory به `lpc:.\SQLSERVER2019` و از TCP به پورت ثبت‌شدهٔ همان Instance روی `127.0.0.1` متصل نشد. `sqlcmd` نیز روی Shared Memory با کد ۱ و پیام `SSL Provider: No credentials are available in the security package` متوقف شد. Session SQL برقرار نشد و هیچ Query به نتیجه نرسید. نقش `sysadmin`، مجوز ایجاد DB، وجود یا مالکیت DBهای هم‌نام و Compatibility واقعی از موتور احراز نشدند.
- **جداسازی مقصدها.** برای Dev از کاتالوگ `InsuranceClaims_Dev` و برای Test از `InsuranceClaims_Test` روی Instance مصوب استفاده می‌شود. هر اتصال باید کاتالوگ خود را صریحاً تعیین کند. Integration Test و پاک‌سازی دادهٔ آزمایشی به کاتالوگ Test محدودند. ایجاد، مالکیت، Compatibility Level 150 و جداسازی عملی دو مقصد به اتصال موفق با حساب مجاز فاقد نقش `sysadmin` وابسته‌اند.
- **حدود و شاهد.** هیچ DB، Schema یا Migration ایجاد یا تغییر نکرد. هش فعلی `NuGet.Config` با Manifest پیشین فرق دارد. در این نشست فایل ویرایش نشد. منبع رسمی بسته و ممیزی و الزام امضا از پیکربندی تأیید شدند و دسترسی NuGet دوباره آزموده نشد. سوابق قبلی و درصد رسمی محفوظ‌اند. شواهد اتصال و هش تغییرات در `.setup/logs/delivery-manifest-task031-s6-sql.json` ثبت شده‌اند.

## شواهد تحویل پیش از S5 و S6

Solution، اسکلت Host/Client، قرارداد عمومی Setup، استانداردها و آزمون پایه تحویل شده‌اند. Smoke مستقل API با Kestrel واقعی روی loopback موفق بود. Restore و Build Solution به‌علت نبود بسته‌های آفلاین احرازشده ناموفق ماندند. اجرای کامل Blazor، انتشار مشترک و کشف و اجرای آزمون‌های xUnit به Restore موفق وابسته‌اند. [راهنمای راه‌اندازی](../PROJECT_SETUP.md) · [شرح و معیارهای کار](TASK-031.md)

## اختیار و ثبت رخدادها

| ADR | اثر |
| --- | --- |
| ADR-235 | شرط F7 نافذ شد و Phase 05 آغاز شد. شاهد موفقیت Commit/Push، تطبیق Changes و Diff و پویش Secrets/PII گزارش مالک است. بررسی زندهٔ Git انجام نشد. |
| ADR-236 | معیارها و وزن‌ها، محدودهٔ Setup، استثنای ابزارهای موجود و شرط منبع آفلاین و SQL خواندنی ثبت شدند. |
| ADR-237 | تلاش پیشین با خواندن پیوست و RTK بیرون Workspace، خواندن زودهنگام CONTEXT/HANDOFF و دو فرمان Git غیرمجاز، و خواندن جداگانهٔ پیوست در نوبت بعد ثبت شدند. در هر دو تلاش طبق گزارش فایل یا Setup پروژه تغییر نکرد. مالک استفاده از همان پیوست را برای ادامه به‌صورت موردی مجاز کرد. پذیرش رخدادها یا رفع اثر گزارش نشده است. |

متن موجود پیوست استفاده شد. چهار سند راهبری به ترتیب AGENTS، AGENT_WORKFLOW، CONTEXT و HANDOFF بررسی شدند. Git، RTK، Profile، نصب، Escalation و شبکهٔ بیرونی در ادامه به کار نرفتند. [دفتر مصوبات](../11-DECISIONS.md#adr-235--احراز-f7-و-آغاز-phase-05)

## محیط و ابزار

| مؤلفه | شاهد |
| --- | --- |
| .NET x64 | فایل `C:/Program Files/dotnet/dotnet.exe` احراز شد. اجرای نخست از SDK پیش‌فرض **11.0.100** فهرست را خواند. SDKهای شاخهٔ ۱۰ شامل **10.0.302، 10.0.400 و 10.0.403** بودند. `global.json` روی **10.0.403** بدون Roll-forward ثابت شد و `--version` همان را داد. |
| Runtime | `Microsoft.NETCore.App` و `Microsoft.AspNetCore.App` نصب‌شده برای شاخهٔ ۱۰ شامل **10.0.10، 10.0.11، 10.0.14، 10.0.15** بودند. پروب HTTP نسخهٔ فعال .NET **10.0.15** را ثبت کرد. |
| قالب و Workload | قالب رسمی Microsoft با `blazor`، `net10.0`، `WebAssembly`، `None`، `--empty`، بدون Restore و بدون Force. Workloadهای اعلام‌شده شامل Android، iOS، Mac Catalyst و MAUI Windows بودند. بستهٔ Runtime نصب‌شدهٔ `Microsoft.NETCore.App.Runtime.Mono.browser-wasm` در مسیر Packs بررسی‌شده یافت نشد. |
| SQL Client | فایل `C:/Program Files/Microsoft SQL Server/Client SDK/ODBC/170/Tools/Binn/SQLCMD.EXE` با ProductVersion **15.0.2000.5** احراز شد. این نسخه متعلق به Client است. سرویس محلی `MSSQL$SQLSERVER2019` در حال اجرا بود. Edition، Patch، حق توسعه، دیتابیس مستقل و Compatibility واقعی با SQL احراز نشدند. به‌علت نبود شاهد DB مستقل مجاز، هیچ اتصال یا Query انجام نشد. هدف طراحی Compatibility 150 طبق خط مبنا برقرار است. |
| مرورگر | Edge **158.0.4370.61** در `C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe` و Chrome **158.0.8127.108** در `C:/Program Files/Google/Chrome/Application/chrome.exe` از فرادادهٔ فایل احراز شدند. اجرای مرورگر منتظر Host و دارایی‌های WASM است. |
| جداسازی | CLI Home، Package Cache، HTTP/Plugin Cache، Scratch، Temp و Log زیر `.setup` هدایت شدند. Telemetry و اعلان Workload غیرفعال شدند. پروب HTTP با Proxy خاموش و Bind محدود به loopback اجرا شد. |

## ساختار و گراف

- `InsuranceClaims.slnx` سه پروژه را دارد. خروجی MSBuild نشان داد `Setup.Tests → Host → Client` و Client بدون ProjectReference است. همهٔ پروژه‌ها `net10.0` هستند و RID ارزیابی‌شدهٔ Client برابر `browser-wasm` است.
- قالب رسمی ابتدا در `.setup/scaffold` تولید شد. پروژه‌های نهایی از ساختار آن با نام‌های `InsuranceClaims.Host` و `InsuranceClaims.Client` و Solution ریشه به‌دست آمدند. Host پوسته عمومی Static SSR، API و انتشار مشترک را تعریف می‌کند. مسیر عمومی `/setup/runtime` یک دکمهٔ آزمایشی به‌صورت Interactive WASM با `prerender: false` دارد. ده مرز IAM/ORG/CASE/DOC/ASM/CLM/CFG/NTF/AUD/RPT در نقشهٔ سمت سرور ثبت شدند.
- مسیر `/api/setup/status` DTO ساختگی `{"status":"ready"}` دارد. سند OpenAPI 3.1 در `/openapi/setup.json` است. پروژه آزمون چهار ورودی `Theory` برای مرز `/api` دارد. Runner در `global.json` به MTP تنظیم شده است.

## بسته‌ها، حقوق و Lock File

| بسته یا دارایی | شاهد قابل ثبت | وضعیت حقوق و استفاده |
| --- | --- | --- |
| `Microsoft.AspNetCore.Components.WebAssembly.Server` و `Microsoft.AspNetCore.Components.WebAssembly` | نامزد مستقیم Host/Client، **10.0.15** از قالب واقعی SDK. برای پروژه‌های `net10.0` ارزیابی شد. | بسته و TFM داخلی آن، حقوق نسخهٔ واقعی، NOTICE، SBOM و advisories تاریخ‌دار احراز نشده‌اند. نسخه‌ها تنها برای پروب Resolving داده شدند و در پروژه Pin نشده‌اند. |
| `Microsoft.NET.ILLink.Tasks`، `Microsoft.NET.Sdk.WebAssembly.Pack`، `Microsoft.AspNetCore.App.Internal.Assets` و `Microsoft.NETCore.App.Runtime.Mono.browser-wasm` | الزامات ضمنی گزارش‌شدهٔ SDK، سه مورد اول حداقل **10.0.14** و Runtime دقیق **10.0.14**. | بستهٔ واقعی، گراف انتقالی، حقوق، NOTICE، SBOM و advisories احراز نشده‌اند. |
| `xunit.v3.mtp-v2` و MTP | نامزد مستقیم **3.2.2** طبق خط مبنا و گراف مورد انتظار xUnit v3 با MTP 2.x. شاهد پیشین Apache-2.0 برای خانواده xUnit و MIT برای MTP در حد مستنداتی است. | بستهٔ واقعی، گراف انتقالی، حقوق تجاری/توزیع نسخهٔ مصرفی، NOTICE، SBOM و advisories تاریخ‌دار احراز نشده‌اند. |
| Shared Framework پروب HTTP | `Microsoft.NETCore.App` و `Microsoft.AspNetCore.App` نصب‌شده و `.setup/http-smoke/packages.lock.json` با گراف **صفر بسته NuGet**. | فایل‌های محلی `dotnet/LICENSE.txt` و `dotnet/ThirdPartyNotices.txt` شناسایی و هش شدند. این شاهد مربوط به نصب محلی است. |

منبع `NuGet.Config` خالی و منابع موروثی پاک شده‌اند. نخستین پروب نشان داد SDK پوشهٔ محلی `library-packs` را ضمنی اضافه می‌کند. این مسیر بستهٔ مورد نیاز را نداشت. منابع ضمنی با تنظیم SDK در هر سه پروژه حذف شدند و ارزیابی MSBuild در هر سه `RestoreAdditionalProjectSources` خالی نشان داد. تکرار پروب فقط با پیکربندی آفلاین تعیین‌شده `NU1100` داد. Cache بسته‌ها صفر ورودی داشت. lockهای ناقص ناشی از Restore ناموفق از پروژه‌ها به Log تشخیصی منتقل شدند. Lock File، SBOM یا فهرست advisories معتبر برای Solution تولید نشد. EF Core SQL Server 10.x، Radzen 11.x، Open XML 3.x و Playwright 1.x طبق خط مبنا برای کار وابسته محفوظ‌اند. [خط مبنای فناوری](../30-TECHNOLOGY_BASELINE.md#سازگاری-شاخهها-و-وضعیت-تصمیمهای-پیشین)

| فرادادهٔ نصب محلی | SHA-256 |
| --- | --- |
| `dotnet/LICENSE.txt` | `7F6839A61CE892B79C6549E2DC5A81FDBD240A0B260F8881216B45B7FDA8B45D` |
| `dotnet/ThirdPartyNotices.txt` | `5E8EF9298926626681F96EC65BAA4A7A5CB79D3651AEF9357E2F118FD4D6B301` |
| `Microsoft.AspNetCore.App/10.0.15/Microsoft.AspNetCore.App.deps.json` | `C2DFE689C31B19CED10067C4FC5A949FD2CE2EC332B882CDE6A64FB9DFA0559A` |

## فرمان‌ها و نتیجهٔ واقعی

فرمان‌های .NET با مسیر ابزار احرازشده و PowerShell بدون Profile اجرا شدند. خروجی خام در `.setup/logs` است.

| فرمان یا وارسی | نتیجه | کد خروج |
| --- | --- | ---: |
| `dotnet --info`، `--list-sdks`، `--list-runtimes`، `--version`، `new list blazor`، `new blazor --help`، `workload list` | اطلاعات محیط، SDK ثابت و قالب رسمی مشاهده شدند. | ۰ هر فرمان |
| `dotnet new blazor --name InsuranceClaims.Host --output src/Web --framework net10.0 --interactivity WebAssembly --auth None --empty --exclude-launch-settings --no-https --no-restore --no-update-check --dry-run` | مسیرها و فایل‌های پیشنهادی بررسی شدند. Dry Run دوم و اجرای واقعی با مقصد `.setup/scaffold` انجام شدند. | ۰ هر فرمان |
| `dotnet new sln --name InsuranceClaims --format slnx --no-update-check`، `dotnet sln InsuranceClaims.slnx add --in-root …`، `dotnet sln InsuranceClaims.slnx list` | Solution ساخته شد و سه پروژه فهرست شدند. | ۰ هر فرمان |
| `dotnet nuget list source --configfile NuGet.Config` و سه ارزیابی `dotnet msbuild -getProperty:TargetFramework,RuntimeIdentifier,RestoreAdditionalProjectSources -getItem:ProjectReference,PackageReference` | منبع پیکربندی‌شده پیدا نشد و گراف پروژه، نسخه‌های نامزد و وضعیت منابع اضافی ثبت شدند. | ۰ هر فرمان |
| `dotnet restore InsuranceClaims.slnx --configfile NuGet.Config --disable-parallel -p:SetupWebAssemblyVersion=10.0.15 -p:SetupXunitPackageVersion=3.2.2` | ابتدا `NU1101` با `library-packs`. تکرار با پاک‌کردن فقط `RestoreAdditionalProjectSources` همان نتیجه را داد. پس از حذف پوشه ضمنی در پروژه‌ها و پروب با `-p:RestorePackagesWithLockFile=false`، `NU1100`. | ۱ هر تلاش |
| `dotnet build InsuranceClaims.slnx --no-restore`، سپس تکرار با خواص دو نسخه نامزد | شکست در گراف غیرقابل Restore، بدون Restore تازه. تکرار نهایی ۱۵ خطا و ۰ هشدار داشت. | ۱ هر تلاش |
| `dotnet test --help` | Help، انتخاب MTP از global.json را نشان داد. Help برای گزینه‌های افزونه تلاش Build کرد و گزارش داخلی Build برابر ۱ داد. خروج فرایند Help برابر صفر بود. lockهای ناقص از مسیر تحویل جدا شدند. | ۰ برای Help |
| `dotnet test --project tests/InsuranceClaims.Setup.Tests/InsuranceClaims.Setup.Tests.csproj --no-build --list-tests --results-directory .setup/test-results --no-launch-profile` | `No test projects were found` در نبود باینری ساخته‌شده. شمار کشف‌شده معتبر، فیلتر، اجرای تست و گزارش Runner **NOT EVALUATED** هستند. | ۱ |
| فراخوانی اولیهٔ اسکریپت Smoke | اجرای فایل اسکریپت با Execution Policy جاری رد شد. خود وارسی سپس با فرمان‌های مستقیم در همان PowerShell بدون Profile انجام شد. تنظیم امنیت سیستم تغییر نکرد. | ۱ |
| `dotnet restore .setup/http-smoke/HttpSmoke.csproj --configfile NuGet.Config`، سپس تکرار با `--locked-mode` | Restore پروب مستقل با گراف صفر بسته و کنترل Lock File موفق شد. | ۰ هر فرمان |
| `dotnet build .setup/http-smoke/HttpSmoke.csproj --no-restore -c Release -p:UseSharedCompilation=false` | Build پروب HTTP از فایل Endpoint واقعی و OpenAPI واقعی موفق شد. | ۰ |
| `dotnet .setup/http-smoke/bin/Release/net10.0/HttpSmoke.dll --urls http://127.0.0.1:0` و درخواست‌های `HttpClient` | Kestrel به `127.0.0.1:63637` Bind شد. پروب HTTP موفق شد و فرایند همان پروب خاتمه یافت. | ۰ برای پروب |

## شاهد HTTP و وضعیت WASM

پروب از `SetupEndpoints.cs` و `wwwroot/openapi/setup.json` واقعی با Shared Framework نصب‌شده استفاده کرد. `GET /api/setup/status` و `GET /openapi/setup.json` پاسخ ۲۰۰ و `application/json` دادند. OpenAPI 3.1 و مقدار `status=ready` پاسخ با هم تطبیق یافتند. با وجود `Accept: text/html`، درخواست‌های GET و POST به `/api/unknown` و GET به `/api/unknown.json` و `/API` پاسخ ۴۰۴ و `application/problem+json` دادند. POST به `/api/setup/status` پاسخ ۴۰۵ و Problem Details داد. `/apiary` خارج از شاخهٔ API، ۴۰۴ گرفت. بدنهٔ Problem Details همان کد HTTP را داشت.

اجرای کامل Host/Client، بارگیری Asset از همان مبدأ، HTML اولیه بدون prerender برای جزء تعاملی، کلیک واقعی WASM و Publish یکپارچه **NOT EVALUATED** هستند. برای تأیید تعامل، معیار برنامه‌ریزی‌شده تغییر `#wasm-check-result` به `data-runtime="browser-wasm"` پس از کلیک روی دکمهٔ Setup است. پروب مستقل API این معیار را نمی‌سنجد.

## ماتریس پنج فعالیت

| فعالیت | وزن فاز | نتیجه | شاهد و مانع |
| --- | ---: | --- | --- |
| آماده‌سازی Git و محیط توسعه | ۲۰٪ | PARTIAL | شاهد مالک و SDK، Runtime، قالب، SQL Client و مرورگر ثبت شدند. منبع بسته‌ها، مقصد مستقل SQL، نسخه/Edition/Patch سرور و حق توسعه بازند. |
| ساختار پروژه .NET 10 | ۳۰٪ | PARTIAL | Solution، SDK ثابت، پروژه‌ها و گراف ایستا، نقشهٔ مرزها و تنظیمات بدون راز موجودند. گراف بسته و Build Solution احراز نشدند. |
| Client و هماهنگی انتشار با Host | ۲۰٪ | PARTIAL | کد Interactive WASM بدون prerender و میزبانی Same-Origin ایجاد شده‌اند. تعامل واقعی، Asset و خروجی Publish نیازمند Restore موفق‌اند. |
| استانداردها و آزمون | ۲۰٪ | PARTIAL | استانداردها، DTO/OpenAPI، واحد آزمایشی و پروب HTTP موجودند. Discovery xUnit/MTP با باینری واقعی، فیلتر و گزارش بازند. |
| اجرای موفق اولیه پروژه‌ها | ۱۰٪ | FAIL | Restore و Build واقعی Solution کد ۱ دادند. Smoke مستقل API موفق بود. Smoke کامل Host/Client وابسته باقی ماند. |

**اجرای ثبت‌شده:** چهار فعالیت PARTIAL و یک فعالیت FAIL.  
**سهم پیشنهادی قابل پذیرش:** صفر واحد از Phase 05 و صفر واحد درصد پروژه با معیار فعلی PLAN، زیرا هیچ فعالیت گروهی تمام معیارهای S1 را احراز نکرد.  
**وضعیت رسمی:** Phase 05 در جریان و **۰٪**، کل پروژه **۲۸٫۰۰٪** و چک‌لیست **۲۰ از ۵۰**. پذیرش، افزایش درصد و خاتمه در اختیار مالک محصول است. هدف در صورت پذیرش کامل **۱۰۰٪ فاز، ۳۰٪ پروژه و ۲۵ از ۵۰** است.

## وابستگی‌های تعیین‌کننده

1. منبع آفلاین قابل‌تطبیق داخل Workspace شامل بسته‌های مستقیم و گراف انتقالی کامل Host/Client و xUnit v3/MTP و بسته‌های ضمنی SDK، با فرادادهٔ نسخه و TFM، منشأ و هش، اسناد حقوق تجاری/توزیع و NOTICE، دادهٔ SBOM و advisories تاریخ‌دار. پس از احراز، Restore با Lock File، Build، Discovery/فیلتر/اجرا، Publish و Smoke واقعی مرورگر قابل تکمیل‌اند.
2. تعیین صریح Instance و DB مستقل محلی و شاهد مجاز بودن استفاده توسعه‌ای. سپس فقط وارسی خواندنی نسخه، Edition، Patch و Compatibility واقعی DB طبق S4 قابل انجام است. ایجاد DB و Migration خارج از مجوز این کارند.

MVP، ۷۹ نامزد جدول، ۱۲ ERD، Q-016/017/024/051، حقوق، امنیت، Tenant، PDF، ده شرط نشان، مسیر نشانی دستی، Providerها و گیت Restore تابع خطوط مبنا هستند. M7 و هشت مسیر آزمون خط مبنا **NOT EVALUATED** هستند. [رجیستری گیت‌ها](TASK-025-TRACEABILITY.md#رجیستری-گیتهای-الزامآور-adr-181)

## Manifest و صیانت از سوابق

فهرست زیر فایل‌های تحویل اصلی را نشان می‌دهد. گزارش حاضر نیز در تحویل است و هش آن در Manifest محلی `.setup/logs/delivery-manifest.json` ثبت شده است. Cache، Temp، Scaffold خام، Lock File ناقص، Log، `bin` و `obj` خارج از فهرست تحویل اصلی هستند. وارسی الگوی محلی روی فایل‌های کد و پیکربندی جدید، صفر تطبیق برای الگوهای Credential بررسی‌شده و URL بیرونی ثبت کرد.

| مسیر | بایت | SHA-256 |
| --- | ---: | --- |
| `InsuranceClaims.slnx` | 278 | `FC6D763032E7EBE0B240F0C4027B21B1AF380BCD9673F6BC13EEB312409D4F3D` |
| `global.json` | 169 | `9142710CF673C402DE476EFD442937896102E4215B0DABDCB7A45780F40128F0` |
| `.gitignore` | 1178 | `B1A7D92A96324339BC9AA7BD371151FC3F0C2EFC4D65B700AEE4E773D657ADE6` |
| `NuGet.Config` | 398 | `8D41BB1260DD77542CA74FF95B77A542442D68D3EEA515199DDB9CB5F94367D0` |
| `.editorconfig` | 1271 | `B6D4A7FD3F396F26B3A1CAA53A41172A7E3F0B1B0AAF1C31D3E52DB3B96B1E7F` |
| `src/Web/InsuranceClaims.Host/InsuranceClaims.Host.csproj` | 996 | `B9CE17CA48EBFF3FE36B1D459B1865FCB0BD0D00B60FFAF7B178D390671A2278` |
| `src/Web/InsuranceClaims.Host/Program.cs` | 677 | `0BA3880DDD117BA5DADCBE99414826C4D38B5BAFC807D7EE8DBDA036EEE850D1` |
| `src/Web/InsuranceClaims.Host/appsettings.json` | 162 | `4D1F7EBD02BC798A43EB5AF80253C7D891A56F04017F9A8C156B9C2890CB3C38` |
| `src/Web/InsuranceClaims.Host/Setup/SetupEndpoints.cs` | 850 | `A1CF7378604B2B9CCA571A23EA0F7669EBB144F1D7F3E9E3013B38AC695CE241` |
| `src/Web/InsuranceClaims.Host/wwwroot/openapi/setup.json` | 725 | `439739D7262B1ABD5E5091B1C7FEC90D934992C297D4E5B943F8E6562289BE4C` |
| `src/Web/InsuranceClaims.Host/Components/_Imports.razor` | 120 | `30C1B3B85A903D2C41E5B781A474307F6C3F42156E34DDDB1F086C5DBCE41E9B` |
| `src/Web/InsuranceClaims.Host/Components/App.razor` | 408 | `BEE585CE327A8C44794E50CC66D25AC48C5013BA6BF97D6F3E79EFB0247F75CB` |
| `src/Web/InsuranceClaims.Host/Components/Routes.razor` | 290 | `29B20BA4EDAF3D4A65FDF95C42CD2E809D514932C40304C56B0055CE6551BD0B` |
| `src/Web/InsuranceClaims.Host/Components/Pages/Home.razor` | 191 | `DC171FC7B0DED4131B5FFEBC2F88598D13E46236CC31E980D17625A3D1540007` |
| `src/Web/InsuranceClaims.Host/wwwroot/app.css` | 205 | `E85B6E509BFF6DD3AA767AA90182E4D5BD1D4F6A4FA7E186DC219AF22557B7CD` |
| `src/Web/InsuranceClaims.Client/InsuranceClaims.Client.csproj` | 846 | `C8C403D3D4D38FE63B8314FD3CEF14F3F6C22EB72F00EF9E39AF1C0E074BC497` |
| `src/Web/InsuranceClaims.Client/Program.cs` | 152 | `E5E9161968268A898FB1373E958BDC5E66535E5337E85FC87875C261596F49AC` |
| `src/Web/InsuranceClaims.Client/ClientAssemblyMarker.cs` | 80 | `8087CC26FA859B9EEB1959EDC0350AE4185FDF54FF8AA2E3000BE7E3B342A806` |
| `src/Web/InsuranceClaims.Client/Pages/RuntimeCheck.razor` | 796 | `107BD1D6A5A9C56E32F0244152F9B720E1DE367563302C1B96059BA5CBA02EEA` |
| `tests/InsuranceClaims.Setup.Tests/InsuranceClaims.Setup.Tests.csproj` | 778 | `AA09A0DEBF12C92ACB6494BE426CB62988BA8DCDD552CD92605FA6ED0E253906` |
| `tests/InsuranceClaims.Setup.Tests/Unit/ApiPathTests.cs` | 446 | `28A5DD758E6B5CE4044EC64053700B3C4F89401FBE89DACB6CCFCCA94F7EE442` |
| `docs/PROJECT_SETUP.md` | 9036 | `318AE5BA657392D4D321576FF737F9ECC6012B79DA6A1EB7B7F24B200EC8A730` |
| `docs/tasks/TASK-031.md` | 2703 | `8A618F02FF4A48186CEE67FC8C645283172D7F07EAC42BC617822147FD1A3B4B` |
| `PLAN.md` | 54795 | `68AF3E3096321A5338FC3F6E62235D5CB1B247864B9588EE7C1174C03B502772` |
| `CONTEXT.md` | 27766 | `E4E73E43F115195757E6028AA9EA227388DF63088712022F4CB6DC8A5CB0695B` |
| `HANDOFF.md` | 31092 | `7B62A099967E261DB2274DB273426602333B3EC84F63F21976A5600AAEC7AC5F` |
| `PROGRESS.md` | 356226 | `BD61E9A6AEA9B99632A1E07EB5083A4B7C9E9D2FBD251DF267366412D23B34BF` |
| `CHECKLIST.md` | 4872 | `1C382D71CCE03786D30F36B82C656912E24D5D0C3DFC8FF47403077FEC577E7C` |
| `docs/11-DECISIONS.md` | 397290 | `38E0CDC23DADB485418604A4307531DF580D66D7370B2097DC769D31B6077FF9` |
| `docs/tasks/TASK-031-COMPLETION.md` | — | هش در Manifest محلی |

### SHA-256 مسیرهای حفاظت‌شده

جدول نخست فقط مسیرهای قابل‌خواندن در محدوده مجاز را پوشش می‌دهد. مقدار پیش و پس هر یک برابر است. دو مسیر فقط‌افزودنی جداگانه با هش پیشوندِ هم‌اندازهٔ نسخه پیشین وارسی شدند.

| مسیر حفاظت‌شده | SHA-256 قبل و بعد |
| --- | --- |
| `AGENTS.md` | `9F7A97F95A61A41C3EE16736AE1F72DC0E4BDF566AB1F817617D386BA120F15F` |
| `docs/AGENT_WORKFLOW.md` | `9C418CDB56756BDBEF4194518E3D9CBDE397984EA00BB20E2775D4DCC0259D50` |
| `docs/10-OPEN_QUESTIONS.md` | `F059C10DD8F45102E0595C0FAF9C5395254F4310E150A08CF08DCED2DF494132` |
| `docs/14-REQUIREMENTS_BASELINE.md` | `92B600FB0133D44423DCD74BBE29BE9B149F1958D587FDEE814B204F3E663CC7` |
| `docs/22-ARCHITECTURE_BASELINE.md` | `95DBFA9031A7039ABFF8528395B9D39E86A3640D52504C0B2C3A330660CCE0D6` |
| `docs/22-ARCHITECTURE_BASELINE_AMENDMENT_V1.1.md` | `37C540017C8E27C14B4E915E0D3E7D5265868D210F7E79EBEA68980B468472E8` |
| `docs/29-DATABASE_BASELINE.md` | `60BB12B09FCD5BBD00258DF79B868540FF8E49AD2B7A59ABC850290D907D2734` |
| `docs/30-TECHNOLOGY_BASELINE.md` | `FF8C10EBF4396C387C00BC259B6D0A9CAE7F5FEE93783B17AA44E1A6535AE7F1` |
| `docs/tasks/PHASE-04-CLOSURE.md` | `DAE1CCCC8382D7DB46D37F9764D94A8A29F0896476C08EFDEAD7AF28F65C4EE5` |
| `docs/tasks/PHASE-04-EXECUTION_PLAN.md` | `022E8671F834946D075DB1E67A90EB799AFE2C7C9B579940BD04B3BA70DEC240` |
| `docs/tasks/PHASE-04-TECHNOLOGY_BASELINE_CANDIDATE_V1.0-R02.md` | `3B7AAE55DE270E1C4062FD273FD8D6DCB609EC28C6C532C97B59B9B3971E8577` |
| `docs/tasks/TASK-025-TRACEABILITY.md` | `5AC71034511D6B10257C733FF952DB7AD68A3646BC9E75FBC7B465DCD31A389B` |

| مسیر فقط‌افزودنی | SHA-256 قبل و پیشوند بعد | SHA-256 کل بعد |
| --- | --- | --- |
| `docs/11-DECISIONS.md` | `49D48EC2CE64D91EF49ED76D9F0BAFEB4134396041021D84CA1907BF17931EE0` | `38E0CDC23DADB485418604A4307531DF580D66D7370B2097DC769D31B6077FF9` |
| `PROGRESS.md` | `7BABB92593647E746788F5F03CE1B8098B57102DDBCB905C47C9477B43EA8883` | `BD61E9A6AEA9B99632A1E07EB5083A4B7C9E9D2FBD251DF267366412D23B34BF` |

وارسی چک‌لیست، ۱۰ مرحله با پنج فعالیت برای هر مرحله و مجموع ۲۰ تیک از ۵۰ فعالیت را تأیید کرد.
