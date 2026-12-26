# بازیابی محیط اجرایی Codex برای TASK-031

## مسیر وارسی‌شده طبق ADR-244

- **NuGet.** هر دو Service Index از داخل `:workspace` خطای TCP `10013` دادند. بازبینی خودکار Codex اجرای موردی Restore رسمی را ممکن کرد. هر دو Service Index پاسخ ۲۰۰ دادند و Restore، Restore قفل‌شده و اعتبارسنجی برخط امضا موفق شدند. برای تکرار از پیکربندی پروژه و همان مسیر رسمی بازبینی استفاده کن. [بازبینی خودکار Codex](https://learn.chatgpt.com/docs/agent-approvals-security#automatic-approval-reviews) · [دستور Restore](../PROJECT_SETUP.md#restore-و-اجرا)
- **اجرای Host و مرورگر.** حساب Sandbox در Data Protection خطای DPAPI و سپس خطای Event Log داشت و درخواست صفحه را با ۵۰۰ پاسخ داد. اجرای موردی همان باینری روی loopback با هویت عادی Windows، پس از بازبینی خودکار، Smoke را برای Build و Publish کامل کرد. [نتیجهٔ اجرا](TASK-031-COMPLETION.md#ادامه-طبق-adr-244)
- **SQL.** `-E -N` در Sandbox با خطای Schannel متوقف شد. در اجرای موردی بازبینی‌شده، نشانی `lpc:.\SQLSERVER2019` با خطای تطبیق نام گواهی متوقف شد. گواهی تنظیم‌شده `localhost` را در CN و SAN دارد. `lpc:localhost\SQLSERVER2019` با `-E -N` اتصال Shared Memory را برقرار کرد و موتور `SQLSERVER2019` نسخهٔ `15.0.2000.5` Standard را گزارش داد. حساب این فرایند عضو `sysadmin` است و فقط آزمون خواندنی هویت و نقش انجام شد. ادامهٔ S6 به حساب Windows مجاز با `IsSysadmin=0`، اختیار لازم طبق ADR-243 و احراز مالکیت و استقلال دو مقصد نیاز دارد. [راهنمای تطبیق نام گواهی SQL](https://learn.microsoft.com/en-us/sql/database-engine/configure-windows/certificate-requirements?view=sql-server-ver17) · [نسخه‌های SQL Server 2019](https://learn.microsoft.com/en-us/troubleshoot/sql/releases/sqlserver-2019/build-versions)
- **MCP.** نمایهٔ `C-Projects-InsuranceClaims` در ریشهٔ همین مخزن به وضعیت `ready` رسید. Watcher روی همین ریشه با راهبرد Git مشاهده شد و Cross-repo برابر `never_run` بود. وارسی چهار فایل C# از Host، Client و Test موفق بود. برای یک فایل Razor پوشش ناقص و برای چهار فایل Razor پوشش غیرقابل استفاده گزارش شد. برای این فایل‌ها منبع مستقیم را بخوان. [تنظیمات Watcher](https://github.com/DeusData/codebase-memory-mcp/blob/v0.12.1/docs/CONFIGURATION.md)

بخش‌های بعد شواهد و گزینه‌های بررسی‌شده پیش از ADR-244 را حفظ می‌کنند. سیاست اجرایی جاری در [ADR-244](../11-DECISIONS.md#adr-244--simplified-development-policy) و روش اجرای موفق در بخش بالاست.

برای پیش‌نمایش Login، آماده‌سازی مقصدهای ۱۵۰ و وارسی از حساب Windows اختصاصی، از [راهنمای SQL همین Task](TASK-031-SQL-SETUP.md) استفاده کن.

**۲۰۲۶-۱۲-۰۶، تهران.** وضعیت **PARTIAL DELIVERY / BLOCKED** است. نخست منشأ سیاست و نتیجهٔ آزمون MXC را بخوان. [گزارش تحویل](TASK-031-COMPLETION.md) · [حدود اجرا](../AGENT_WORKFLOW.md#مجوزهای-دائمی-اجرا)

## منشأ محدودیت شبکه

فرادادهٔ نشست VS Code `0.174.0-alpha.17` مقدار `workspace-write` با `network_access=false` و Permission Profile با `network=restricted` ثبت کرد. فرایند ابزار نیز `CODEX_PERMISSION_PROFILE=:workspace` و `CODEX_SANDBOX_NETWORK_DISABLED=1` دارد. قانون فعال خروجی `codex_sandbox_offline_block_outbound` در `HKLM\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules` پیدا شد و شناسهٔ حساب جاری در محدودهٔ همان قانون بود. سرویس Windows Firewall در حال اجرا بود. منشأ اجرایی انسداد، **پروفایل داخلی `:workspace` به همراه اجرای Offline در Sandbox بومی Codex** است. خاموش بودن شبکه رفتار پیش‌فرض این پروفایل است. [شبکه در Codex](https://learn.chatgpt.com/docs/agent-approvals-security) · [کد انتخاب حساب](https://github.com/openai/codex/blob/rust-v0.172.0/codex-rs/windows-sandbox-rs/src/setup.rs#L3519-L3538)

در تنظیم کاربر، `[windows] sandbox = "elevated"` و اعتماد پروژه ثبت شده‌اند. فایل سیستم `C:\ProgramData\OpenAI\Codex\requirements.toml`، تنظیم پروژه و دو فایل شناخته‌شدهٔ Cache سیاست ابری یافت نشدند. برچسب `managed` در فراداده نوع اجرای Sandbox است. برای انتساب انتخاب پروفایل به سیاست سازمانی معین، شاهد مستقلی در این نشست به‌دست نیامد. اگر حساب سازمانی استفاده می‌شود، از ترمینال عادی پروژه، همان نسخهٔ Codex را تعاملی باز کن و `/status` و سپس `/debug-config` را بزن. در `Requirements` منشأ محدودیت برای Network یا Permission Profiles و در `Config layer stack` نام لایهٔ مؤثر را ثبت کن. [عیب‌یابی Sandbox](https://learn.chatgpt.com/docs/windows/windows-sandbox) · [احراز منشأ Requirements](https://learn.chatgpt.com/docs/enterprise/configuration-server#verify-the-configuration-in-codex)

## سازگاری Windows MXC

Windows 11 Home x64 نسخهٔ `26H2` با Build `26300.10075` از حداقل Process Isolation مایکروسافت برای همین شاخه، `26300.9550`، بالاتر است. باینری VS Code `0.174.0-alpha.17` از سینتکس رسمی آزمون MXC پشتیبانی کرد. لاگ محلی `MXC availability: true` هم داشت. اجرای آزمون رسمی در نشست فعلی، هنگام `CreateProcessSecurityEnvironment` با `0x80070002` و کد خروج ۱ متوقف شد. قابلیت سیستم شناسایی شده و راه‌اندازی واقعی در این مسیر شکست خورده است. علت دقیق خطای ساخت محیط از این کد به‌تنهایی تعیین نمی‌شود. نتیجه برای نشست عادی مالک هنوز مشاهده نشده است. [جدول ساخت‌های Microsoft](https://github.com/microsoft/mxc/blob/main/docs/backends/process-container/os-version-support.md) · [آزمون رسمی OpenAI](https://developers.openai.com/codex/windows)

برای تفکیک خطای اجرای تودرتو از خطای میزبان، مالک آزمون را یک‌بار از PowerShell عادی و بدون Profile، در ریشهٔ پروژه و با همان باینری اجرا کند. فرمان داخل MXC اجرا می‌شود و تنظیم ذخیره‌شده را تغییر نمی‌دهد.

```powershell
$codex = "$env:USERPROFILE/.vscode/extensions/openai.chatgpt-26.1201.41126-win32-x64/bin/windows-x86_64/codex.exe"
$cmd = Join-Path ([Environment]::GetFolderPath('System')) 'cmd.exe'
& $codex -c 'windows.sandbox="mxc"' sandbox --include-managed-config --permission-profile ':workspace' -- $cmd /d /c 'echo MXC_OK'
"ProbeExit=$LASTEXITCODE"
```

تنها بعد از `MXC_OK` و خروج ۰، می‌توان اجرای Native MXC را برای همین مسیر در نظر گرفت. برای استفادهٔ دائم پس از تأیید مالک، `[features] prefer_mxc = true` در تنظیم مناسب همان اجرا، با `elevated` به‌عنوان fallback، رفتار مستند را انتخاب می‌کند. اگر آزمون عادی خطا داد، بیلد Windows، نسخهٔ باینری و سطر خطای پالایش‌شدهٔ لاگ Sandbox را به پشتیبانی OpenAI ارائه کن. [راهنمای MXC و ارسال تشخیص](https://learn.chatgpt.com/docs/windows/windows-sandbox)

## تشخیص

| مسیر | شاهد اجرا | نتیجه |
| --- | --- | --- |
| Codex و PATH | Windows PowerShell 5.1 در نشست جاری با هویت `CodexSandboxOffline` اجرا شد. `Get-Command whoami.exe` نتیجه نداد، مسیر کامل فایل کار کرد و `System32` در `PATH` فرایند نبود. | هویت با گزارش مالک از `codex sandbox` یکسان است. فایل اجرایی Codex قابل‌کشف از این نشست متعلق به VS Code و نسخهٔ `0.174.0-alpha.17` است. `0.172.0` نسخهٔ گزارش‌شدهٔ مالک است. نسخه و تنظیم مؤثر Desktop مستقلاً مشاهده نشد. |
| سیاست اجرا | پروفایل مؤثر نشست `:workspace` با شبکهٔ خاموش است و قانون خروجی Offline به حساب فرایند اعمال می‌شود. | برای نام و محل منبع، بخش [منشأ محدودیت شبکه](#منشأ-محدودیت-شبکه) را ببین. |
| NuGet | خطای `10013` برای `api.nuget.org` در گزارش قبلی و برای `data.nuget.org` در همین نشست، در سطح سوکت و پیش از HTTP/TLS ثبت شد. | مانع فعلی، دسترسی خروجی مؤثر است. چهار آرشیو SDK نسخهٔ `10.0.14` با فایل SHA-512 مجاور تطبیق داشتند و `.signature.p7s` داشتند. این شاهد فقط سلامت محلی و وجود امضا را نشان می‌دهد. هر سه Lock File فاقد مراجع صریح لازم برای گراف کامل‌اند. نامزدهای بررسی قبلی WASM `10.0.15` و xUnit `3.2.2` در Cache پروژه و در مسیرهای دقیق Cache کاربر یافت نشدند. |
| SQL Server | Shared Memory برای `MSSQL15.SQLSERVER2019` فعال است. ODBC Driver 17 با `-E -N` روی `lpc:` کد ۱ و خطای SSL Provider داد. آزمون مستقل `AcquireCredentialsHandleW` در همین Sandbox، بدون SQL و بدون برقراری اتصال شبکه، `0x8009030E (SEC_E_NO_CREDENTIALS)` داد. | Schannel تحت هویت جاری نتوانست credential خروجی را بگیرد. اتصال پیش از اجرای Query متوقف شد. وضعیت پذیرش Windows Login، اختیارات و DBها از موتور هنوز احراز نشده است. گواهی تنظیم‌شدهٔ SQL در مخزن ماشین، کاربرد Server Authentication و تاریخ انقضای `2027-11-07` دارد. این مشاهده زنجیره، تطبیق نام یا دسترسی کلید سرویس را احراز نمی‌کند. [مرجع Schannel](https://learn.microsoft.com/en-us/windows/win32/secauthn/acquirecredentialshandle--schannel) |
| MCP | ابزارهای `index_status`، `check_index_coverage`، `get_architecture` و `search_graph` پاسخ دادند و برای پروژه نمایه‌ای گزارش نکردند. | اتصال ابزار احراز شد. اجرای موفق جست‌وجو روی نماد و تحلیل معماری در انتظار نمایه است. Shell به باینری MCP و فایل مهارت دسترسی نداشت. تنظیمات مؤثر Daemon احراز نشدند. |

## پیکربندی و بازیابی NuGet

`NuGet.Config` فقط `https://api.nuget.org/v3/index.json` را برای بسته و `https://data.nuget.org/v3/index.json` را برای Audit ثبت می‌کند. تنها تغییر این نشست، نشانی Audit بود. مقدار `signatureValidationMode=require`، سه اثرانگشت SHA-256 از NuGet.org و `allowUntrustedRoot=false` با راهنمای رسمی تطبیق داده شدند. SDK `10.0.403` با CLI و منبع بسته با `dotnet nuget list source --configfile NuGet.Config` وارسی شدند. [منابع ممیزی NuGet](https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages) · [گواهی‌های Repository Signing](https://devblogs.microsoft.com/dotnet/the-nuget-org-repository-signing-certificate-will-be-updated-as-soon-as-april-8th-2024/)

در policy مدیریت‌شده برای همین Workspace، مسیر مستقیم فقط با Proxy اجباری و فهرست مجاز دقیق دو دامنهٔ `api.nuget.org` و `data.nuget.org` قابل بررسی است. Service Index بسته، `PackageBaseAddress`، Registration و Repository Signatures را روی `api.nuget.org` معرفی می‌کند. Service Index ممیزی، `VulnerabilityInfo` را روی `data.nuget.org` معرفی می‌کند. مقصد لازم برای دادهٔ ممیزی، هر redirect واقعی و فرادادهٔ زنجیره و ابطال گواهی پس از دسترسی به همان منابع احراز شود. هر میزبان اضافه به شاهد ضرورت و مجوز منطبق با S5 وابسته است. [Service Index بسته](https://api.nuget.org/v3/index.json) · [Service Index ممیزی](https://data.nuget.org/v3/index.json)

برای مسیر مستقیم، یک Permission Profile جدا بر پایهٔ `:workspace` با Proxy اجباری و دامنه‌های دقیق لازم است. `network.enabled` به‌تنهایی دامنه‌ها را محدود نمی‌کند. در IDE، محل مشاهدهٔ تنظیم کاربر **Codex ⚙ → Codex Settings → Open config.toml** است. تنظیم محلی مخصوص همین پروژه در `C:\Projects\InsuranceClaims\.codex\config.toml` بارگذاری می‌شود، چون پروژه Trusted است. آن مسیر برای عامل فقط‌خواندنی است. قبل از انتخاب مسیر محلی، پشتیبانی Proxy در نسخهٔ هدف و نبود الزام بالادستی را با `/debug-config` احراز کن. [پیکربندی Codex در IDE](https://learn.chatgpt.com/docs/config-file/config-basic) · [راهنمای Permission Profiles](https://learn.chatgpt.com/docs/permissions)

اگر منشأ بالادستی Agent Security تأیید شد، مالک Workspace یا دارندهٔ نقش Codex Admin به **Admin Console → Agent Security → Overrides → سیاستِ اختصاصی → Local Environments → Windows → Requirements → Network use controls** برود. گزینه‌های **Managed networking** و **Only allow domains added by admins** روی On باشند. دو قانون Allow دقیق ثبت و مقادیر ارث‌رسیده وارسی شوند. در **Requirements → Edit as TOML**، پروفایل واجد شبکه و محدود به محیط اختصاصی نیز لازم است. برای سیاست دستگاه، همین تنظیمات از `%ProgramData%\OpenAI\Codex\requirements.toml` قابل توزیع است و باید در محیط اجرایی اختصاصی اعمال شود. از نسخهٔ سیاست مؤثر پشتیبان بگیر. اگر دامنهٔ اثر به همین محیط محدود نمی‌شود، مسیر Cache را انتخاب کن. [تنظیمات مدیریت‌شده و کنترل شبکه](https://learn.chatgpt.com/docs/enterprise/managed-configuration#configure-network-access)

```toml
default_permissions = "insuranceclaims_nuget"

[allowed_permission_profiles]
":read-only" = true
insuranceclaims_nuget = true

[permissions.insuranceclaims_nuget]
extends = ":workspace"

[permissions.insuranceclaims_nuget.network]
enabled = true

[experimental_network]
enabled = true
managed_allowed_domains_only = true

[experimental_network.domains]
"api.nuget.org" = "allow"
"data.nuget.org" = "allow"
```

این نمونه برای بازبینی در سیاست اختصاصی است و اعمال نشده است. پشتیبانی Windows از کنترل شبکه محدود و وابسته به Backend است. MXC برای Proxy مدیریت‌شده به `allow_local_binding=true` نیاز دارد. آن گزینه دسترسی مستقیم دوسویهٔ host loopback را باز می‌کند و بررسی اضافهٔ مقصد خصوصی در Proxy را برمی‌دارد. مسیر NuGet را از تصمیم SQL جدا نگه دار و صرف نیاز به NuGet این گزینه را فعال نکن. بعد از هر تغییر سیاست، وضعیت Backend و فهرست مجاز مؤثر را در نشست تازه احراز کن. [محدودیت شبکهٔ MXC](https://learn.chatgpt.com/docs/windows/windows-sandbox#enable-mxc)

پس از اعمال سیاست، از نشست تازهٔ همان Workspace و Shell بدون Profile اجرا کن و برای هر دو مقصد، HTTP 200 را ثبت کن. حضور حساب Offline در حالت Proxy اجباری می‌تواند طبیعی باشد.

```powershell
& (Join-Path ([Environment]::GetFolderPath('System')) 'whoami.exe')
Get-Command codex.exe | Select-Object Name, Source
& (Get-Command codex.exe).Source --version
foreach ($uri in @('https://api.nuget.org/v3/index.json', 'https://data.nuget.org/v3/index.json')) {
    $result = Invoke-WebRequest -UseBasicParsing -Uri $uri -TimeoutSec 10 -MaximumRedirection 0 -ErrorAction Stop
    "{0} {1}" -f $result.StatusCode, $uri
}
```

پس از موفقیت آزمون شبکه، طبق [مراحل Restore پروژه](../PROJECT_SETUP.md#restore-و-اجرا) نسخه‌های مصوب را تنظیم کن، Restore واقعی Solution را با Audit روشن و حالت `all` انجام بده و هشدارهای دسترسی به Audit را به‌عنوان مانع ثبت کن. پس از احراز اصالت، TFM، گراف، حقوق، NOTICE، SBOM و advisories تاریخ‌دار، Restore قفل‌شده را در نشست تازه تکرار کن.

اگر policy مسیر مستقیم را فراهم نمی‌کند، مالک می‌تواند مجموعهٔ کامل و فقط خواندنی آرشیوهای رسمی و شواهد S5 را در `.setup/offline-feed` تحویل دهد. برای نصب از پوشهٔ محلی، پیکربندی مجزای داخل `.setup` با منبع یگانهٔ همان پوشه، Cache مقصد خالی و الزام امضا و همان Trusted Signers به کار برود. حساب مجاز تأمین‌کننده، Audit رسمی تاریخ‌دار را برای همان گراف قفل‌شده ثبت کند. تا احراز ممیزی رسمی، نتیجهٔ نصب آفلاین معادل پذیرش S5 محسوب نمی‌شود. Cache جزئی موجود برای اجرای این مسیر کافی نیست.

## بازیابی SQL

MXC از حساب اختصاصی Legacy استفاده نمی‌کند، اما مستندات، رفع `0x8009030E` یا پذیرش Windows Integrated Authentication را تضمین نمی‌کنند. آزمون فعلی MXC پیش از شروع فرایند متوقف شد. پس از موفقیت آزمون Native MXC در محیط مجاز، ابتدا Schannel و سپس اتصال رمزنگاری‌شدهٔ همین Instance را زیر همان هویت محدود وارسی کن. اگر هویت مجاز و Schannel سالم در MXC احراز نشد، گزینهٔ مستقل برای تأیید مالک، اجرای مدیریت‌شدهٔ Windows با شناسنامهٔ Windows محدود به دو DB مصوب است. WSL جایگزین مستقیم Shared Memory و احراز هویت Windows محلی در این سناریو محسوب نمی‌شود. [Windows MXC](https://learn.chatgpt.com/docs/windows/windows-sandbox) · [مرجع credential در Schannel](https://learn.microsoft.com/en-us/windows/win32/secauthn/acquirecredentialshandle--schannel)

آزمون مقایسه‌ای زیر را مالک یک‌بار در PowerShell عادی با `-NoProfile`، همان کلاینت ODBC و Windows Authentication اجرا کند. تنها کد خروج و ستون‌های تشخیصی لازم‌اند. این فرمان به `master` وصل می‌شود و فقط فرادادهٔ نشست و اختیار فعلی را می‌خواند. موفقیت در SSMS زمانی کنترل مقایسه‌ای این آزمون است که پروتکل و الزامات TLS هم یکسان باشند. [مرجع Shared Memory](https://learn.microsoft.com/en-us/sql/tools/configuration-manager/creating-a-valid-connection-string-using-tcp-ip) · [راهنمای sqlcmd](https://learn.microsoft.com/en-us/sql/tools/sqlcmd/sqlcmd-utility?view=sql-server-ver16)

```powershell
$sqlcmd = 'C:/Program Files/Microsoft SQL Server/Client SDK/ODBC/170/Tools/Binn/SQLCMD.EXE'
$query = @'
SET NOCOUNT ON;
SELECT SERVERPROPERTY('InstanceName') AS InstanceName,
       CONNECTIONPROPERTY('net_transport') AS Transport,
       CONNECTIONPROPERTY('auth_scheme') AS AuthScheme,
       IS_SRVROLEMEMBER('sysadmin') AS IsSysadmin,
       HAS_PERMS_BY_NAME(NULL, NULL, 'CREATE ANY DATABASE') AS CanCreate;
'@
& $sqlcmd -S 'lpc:.\SQLSERVER2019' -E -N -d master -l 5 -b -Q $query
"ExitCode=$LASTEXITCODE"
```

اگر آزمون مالک موفق شد، رفع مانع بعدی به محیط اجرای مورد پشتیبانی با هویت Windows تأییدشده و Schannel سالم برای همین Workspace وابسته است. اگر همان خطا تکرار شد، مدیر SQL/Windows پیش از هر اعطای دسترسی، TLS کلاینت و گواهی Instance را بررسی کند. پس از موفقیت در محیط مجاز، حساب اجرای عادی باید `IsSysadmin=0` داشته باشد. موجودیت، مالکیت و استقلال دو DB هم‌نام را پیش از تغییر بررسی کن. ایجاد DB در صورت نیاز با هویت مجاز محدود جدا انجام شود. برای اجرای عادی، دسترسی ضروری در هر کاتالوگ با حساب مناسب Dev/Test تعیین و بررسی شود. معیار قبولی، اتصال رمزنگاری‌شدهٔ اعتبارسنجی‌شده به هر کاتالوگ، `compatibility_level=150`، شواهد تفکیک و احراز حدود دسترسی از دید حساب اجرا و فرادادهٔ مجاز است. [ADR-243](../11-DECISIONS.md#adr-243--مصوبه-تکمیلی-s6-برای-پایگاههای-توسعه-و-آزمون)

## بازیابی MCP

پیش از ADR-244، `list_projects` صفر پروژه گزارش کرد. Shell به باینری و Cache پیش‌فرض `_config.db` دسترسی خواندن نداشت. وابستگی Pipeline نسخهٔ `v0.12.1` به `git rev-parse --show-toplevel` با منع Git در ADR-240 تعارض داشت. پس از لغو آن منع، نمایه‌سازی همین مخزن و وارسی `index_status`، `check_index_coverage`، `get_architecture` و `search_graph` انجام شد. `.gitignore` و قواعد کشف ابزار مسیرهای خصوصی و خروجی‌های محلی موجود را کنار گذاشتند. [Pipeline](https://github.com/DeusData/codebase-memory-mcp/blob/v0.12.1/src/pipeline/pipeline.c) · [قواعد کشف و Ignore](https://github.com/DeusData/codebase-memory-mcp/blob/v0.12.1/docs/cbmignore.md)

## بازگشت

نسخهٔ پیش از تغییر در `.setup/logs/NuGet.Config.task031-before-audit-source.bak` با SHA-256 برابر `94A9270DD807E92FCFF84B8D151830125B9DE759332B4A1A6CE95B48D964B3F2` ذخیره و با اصل تطبیق داده شد. برای حفظ ویرایش‌های بعدی، فقط مقدار URL در `auditSources` را از `https://data.nuget.org/v3/index.json` به `https://api.nuget.org/v3/index.json` بازگردان. نسخهٔ پشتیبان مرجع بایت‌به‌بایت است. اثر تغییر اجرایی این نشست به همین پیکربندی پروژه محدود بود.

اگر سیاست پیشنهادی در آینده اعمال شد، مدیر سیاست برای بازگشت، نسخهٔ همان محیط را بازیابی و سیاست مؤثر را در یک نشست تازه بررسی کند.
