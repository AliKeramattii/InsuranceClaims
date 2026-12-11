# راه‌اندازی محلی InsuranceClaims

این تحویل اسکلت عمومی Phase 05 برای توسعه روی ‎.NET 10 است. وضعیت تحویل، شواهد عملی و وابستگی‌های باز در گزارش TASK-031 ثبت‌اند. [گزارش تحویل](tasks/TASK-031-COMPLETION.md)

## مرز پروژه‌ها

| پروژه یا مسیر | مسئولیت |
| --- | --- |
| `InsuranceClaims.slnx` | Solution پروژه‌های `net10.0` |
| `src/Modules/InsuranceClaims.Modules.*` | ده ماژول سمت سرور با مرز و جهت وابستگی مصوب ([TASK-032](tasks/TASK-032.md)) |
| `tests/InsuranceClaims.Architecture.Tests` | تست خودکار مرز و وابستگی ماژول‌ها |
| `tests/InsuranceClaims.Integration.Tests` | تست روی SQL Server واقعی؛ اجرا با `scripts/Test-SqlIntegration.ps1` در حساب `IC_Developer` |
| `src/Web/InsuranceClaims.Host` | میزبان ASP.NET Core، پوستهٔ عمومی Static SSR، API عمومی و ورودی انتشار مشترک |
| `src/Web/InsuranceClaims.Client` | Blazor WebAssembly، اجزای تعاملی و قراردادهای عمومی مصرف‌کنندهٔ HTTP |
| `tests/InsuranceClaims.Setup.Tests` | آزمون Setup با xUnit v3 و Microsoft.Testing.Platform |
| `.setup` | فضای محلی SDK، NuGet، Temp، آزمون، گزارش خام و خروجی تشخیصی |

گراف پروژه‌های وب از `Setup.Tests` به `Host` و از `Host` به `Client` و ماژول‌هاست. Client به اسمبلی سمت سرور ارجاع ندارد. Host صفحات و دارایی‌های WASM و API را از همان مبدأ عرضه می‌کند و واحد انتشار است. مسیر عمومی `/` پوسته Static SSR است. مسیر ساختگی `/setup/runtime` در Client به‌صورت Interactive WebAssembly با `prerender: false` تعریف شده است. پیاده‌سازی صفحات حفاظت‌شده تابع IAM و کنترل منبع و Tenant در Backend و اجرای Interactive WASM بدون prerender است. اسکلت عمومی فقط وضعیت ثابت Setup را ارائه می‌دهد.

## نقشه مرزهای سمت سرور

برش‌های عمودی هر ماژول سمت سرور در مرز مالک همان قابلیت قرار می‌گیرند. جهت وابستگی و قرارداد مالک طبق خط مبنای معماری است. Setup به ایجاد پوشهٔ خالی یا Class Library برای هر مرز نیاز ندارد. [گراف و حدود مالکیت](22-ARCHITECTURE_BASELINE.md) · [مرز Host و Client](22-ARCHITECTURE_BASELINE_AMENDMENT_V1.1.md#مدل-b-مصوب-در-fe-01-و-fe-02)

| مرز | مالکیت منطقی |
| --- | --- |
| IAM | هویت، احراز، نشست، لغو و نقش سراسری |
| ORG | سازمان، Tenant، عضویت و تفویض |
| CASE | مالکیت و چرخه پرونده |
| DOC | مدرک، نسخه، فراداده و کنترل تحویل |
| ASM | نوبت، تخصیص و گزارش ارزیابی |
| CLM | درخواست، مبلغ، تخصیص، پرداخت و مغایرت |
| CFG | برند، تنظیمات و Feature Flag مصوب |
| NTF | اعلان، وضعیت تحویل و Retry |
| AUD | شواهد فقط‌افزودنی و دسترسی ممیزی |
| RPT | نماهای خواندنی، جست‌وجو، گزارش و Export |

## اتصال SQL محلی

روی رایانه دارای SQL Server 2022 Express، نام Instance ‏`SQLEXPRESS` جایگزین `SQLSERVER2019` می‌شود. این انحراف فقط برای توسعه و آزمون است. [ADR-248](11-DECISIONS.md#adr-248--انحراف-محیط-توسعه-sql-server-2022-express) · [آماده‌سازی](tasks/TASK-032-SQL-SETUP.md)

ابزار SQL را در نشست Windows حساب محلی `IC_Developer` اجرا کن. Windows Authentication و Shared Memory با `lpc:localhost\SQLSERVER2019`، رمزنگاری و اعتبارسنجی گواهی را به کار ببر. کاتالوگ توسعه `InsuranceClaims_Dev` و کاتالوگ آزمون `InsuranceClaims_Test` است. مقصد را در هر فرمان صریح تعیین کن. برای ابزارهای ODBC از `sqlcmd -E -N` و `-d` مطابق راهنمای وارسی استفاده کن. نام `localhost` با گواهی SQL نصب‌شده تطبیق دارد. مالک وارسی هر دو کاتالوگ را با حساب محدود تکمیل کرد. مجوز `VIEW DEFINITION` روی Schema `dbo` است. [راهنمای SQL](tasks/TASK-031-SQL-SETUP.md#۳-وارسی-از-نشست-واقعی-حساب-توسعه) · [شاهد پذیرش SQL](tasks/TASK-031-COMPLETION.md#وارسی-sql-پس-از-آمادهسازی-مالک)

نمونهٔ تنظیم SqlClient برای ابزارهای بعدی با مقصد صریح و بدون راز:

```text
Data Source=lpc:localhost\SQLSERVER2019;Initial Catalog=InsuranceClaims_Dev;Integrated Security=True;Encrypt=True;TrustServerCertificate=False
```

برای آزمون، `Initial Catalog` را روی `InsuranceClaims_Test` بگذار. این تنظیم برای اتصال Provider پس از احراز نسخه و گراف آن کاربرد دارد. اسکلت فعلی مسیر HTTP/WASM را مستقل اجرا می‌کند. رفتار EF Core، Migration و تست موتور تابع گیت Phase 06 است. [پارامترهای SqlClient](https://learn.microsoft.com/en-us/sql/connect/ado-net/connection-options) · [گیت فناوری SQL](tasks/PHASE-04-CLOSURE.md#شرایط-شروع-phase-05-و-احرازهای-project-setup)

اتصال مستقیم Codex با حساب محدود در وضعیت **NOT VERIFIED** است و پیش از عملیات وابستهٔ Backend باید احراز شود. هویت واقعی فرایند را در همان فراخوانی با `WindowsIdentity.GetCurrent().Name` کنترل کن و وارسی SQL را فقط تحت `IC_Developer` ادامه بده. در تلاش‌های ثبت‌شده، Sandbox با هویت جدا و اجرای بازبینی‌شده با حساب عادی مالک انجام شد. [سوابق اتصال](tasks/TASK-031-COMPLETION.md#وارسی-sql-پس-از-آمادهسازی-مالک)

## استانداردهای کد و آزمون

- از PascalCase برای نوع و عضو عمومی و camelCase برای متغیر محلی و پارامتر استفاده کن. Nullable در هر پروژه فعال است. اعتبارسنجی در مرز ورودی انجام شود. برای I/O از Async، پسوند `Async` و انتقال `CancellationToken` از ورودی به وابستگی استفاده کن.
- Endpoint، ورودی/خروجی DTO و قواعد هر برش را در مرز ماژول مالک نگه دار. در Modular Monolith، فرمان به قرارداد مالک می‌رود. Entity و Persistence سمت سرور می‌مانند. Tenant، نقش و حق همان منبع در Backend احراز می‌شوند.
- برای HTTP از منابع REST، متد و Status Code مناسب و DTOهای عمومی کمینه استفاده کن. تغییر قرارداد همراه OpenAPI و آزمون انجام می‌شود. `GET /api/setup/status` DTO ثابت `{"status":"ready"}` دارد و OpenAPI ثابت آن در `/openapi/setup.json` عرضه می‌شود. خطاهای API با `application/problem+json` و Status Code متناظر ثبت می‌شوند. مسیر API ناموجود وارد پوسته HTML نمی‌شود.
- Log شامل اطلاعات عملیاتی کمینه و شناسه هم‌بستگی در صورت نیاز است. Secret، توکن، Header کامل، داده مشتری، محتوای فایل و جزئیات حساس در DTO، خطای HTTP یا Log ثبت نشوند. تنظیمات نمونه فاقد اطلاعات دسترسی‌اند.
- **Unit** با xUnit v3/MTP و داده ساختگی، قاعده یا مرز را مستقل می‌سنجد. آزمون پایه مرز واقعی `/api` را با چهار ورودی شامل حروف بزرگ و مسیر مشابه بررسی می‌کند. **HTTP** پاسخ، قرارداد و خطای Kestrel محلی را جدا می‌سنجد. **SQL** به Instance و DB مستقل مجاز، موتور واقعی و داده ساختگی نیاز دارد. **Browser** اجرا و تعامل واقعی Client را روی Host loopback و مرورگر با Profile موقت داخل `.setup` می‌سنجد. Discovery، فیلتر، اجرا و Exit Code جدا ثبت شوند.

## Restore و اجرا

اگر Sandbox اتصال NuGet یا اجرای Host را محدود کرد، از مسیر بازبینی رسمی Codex طبق [بازیابی محیط TASK-031](tasks/TASK-031-CODEX-RECOVERY.md) استفاده کن. منبع بسته `api.nuget.org` و منبع ممیزی `data.nuget.org` است.

SDK در `global.json` روی `10.0.403` ثابت است و `dotnet test` روی MTP تنظیم شده است. فایل‌های پروژه، WASM نسخهٔ `10.0.15` و xUnit v3/MTP نسخهٔ `3.2.2` را تثبیت می‌کنند. `NuGet.Config` امضای بسته را لازم می‌داند. Restore را با Lock File و ممیزی کل گراف اجرا کن. برای تغییر وابستگی، شواهد اصالت، TFM، مجوز، NOTICE، SBOM و advisories را تازه کن. [ADR-238](11-DECISIONS.md#adr-238--مجوز-s5-برای-nuget-رسمی) · [وابستگی‌ها](dependencies/NOTICE.md)

دستورها را از ریشه Workspace در PowerShell اجرا کن.

```powershell
$dotnet = 'C:/Program Files/dotnet/dotnet.exe'
$state = Join-Path (Get-Location).Path '.setup'
foreach ($name in @('cli','packages','http-cache','plugins-cache','scratch','temp','test-results','publish')) {
    New-Item -ItemType Directory -Force -Path (Join-Path $state $name) | Out-Null
}
$env:DOTNET_CLI_HOME = Join-Path $state 'cli'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
$env:NUGET_PACKAGES = Join-Path $state 'packages'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $state 'http-cache'
$env:NUGET_PLUGINS_CACHE_PATH = Join-Path $state 'plugins-cache'
$env:NUGET_SCRATCH = Join-Path $state 'scratch'
$env:TEMP = Join-Path $state 'temp'
$env:TMP = $env:TEMP

$testProject = 'tests/InsuranceClaims.Setup.Tests/InsuranceClaims.Setup.Tests.csproj'
$hostProject = 'src/Web/InsuranceClaims.Host/InsuranceClaims.Host.csproj'
$auditErrors = '-p:WarningsAsErrors=NU1900%3BNU1901%3BNU1902%3BNU1903%3BNU1904%3BNU1905'
& $dotnet restore InsuranceClaims.slnx --configfile NuGet.Config --locked-mode -p:NuGetAudit=true -p:NuGetAuditMode=all $auditErrors
if ($LASTEXITCODE -ne 0) { throw 'Locked restore failed' }
```

پس از احراز ممیزی، حقوق و گراف کامل بسته‌ها، اجرای زیر را در همان نشست ادامه بده.

```powershell
& $dotnet build InsuranceClaims.slnx --no-restore -c Release
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
& $dotnet test --project $testProject --no-build -c Release --list-tests --results-directory .setup/test-results
& $dotnet test --project $testProject --no-build -c Release --minimum-expected-tests 4 --results-directory .setup/test-results
& $dotnet test --project $testProject --no-build -c Release --filter-class InsuranceClaims.Setup.Tests.Unit.ApiPathTests
& $dotnet publish $hostProject --no-restore -c Release -o .setup/publish
Push-Location .setup/publish
try {
    & $dotnet InsuranceClaims.Host.dll --urls http://127.0.0.1:0 '--Logging:LogLevel:Microsoft.Hosting.Lifetime=Information'
} finally {
    Pop-Location
}
```

کد خروج هر فرمان را بررسی کن. برای Smoke مرورگر، پورت loopback را از پیام Host بگیر. در Build و Publish بارگیری دارایی‌ها از همان مبدأ، وضعیت ۴۰۴ و Problem Details برای API ناشناخته، غیبت مؤلفهٔ تعاملی در HTML اولیه و تغییر `#wasm-check-result` به `data-runtime="browser-wasm"` پس از کلیک روی `#wasm-check-button` را بسنج. Profile موقت مرورگر را در `.setup` نگه دار.

Smoke راه‌اندازی با HTTP روی loopback احراز شده است. پیش از کار وابسته به HTTPS، وجود و اعتماد گواهی توسعه را در هویت اجراکنندهٔ Host با `dotnet dev-certs https --check` و `dotnet dev-certs https --check --trust` بسنج. این گواهی برای ASP.NET Core است. گواهی SQL در اتصال رمزنگاری‌شدهٔ SQL به‌صورت مستقل اعتبارسنجی می‌شود. [گزینه‌های dotnet dev-certs](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-dev-certs)
