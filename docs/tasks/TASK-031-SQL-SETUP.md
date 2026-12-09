# آماده‌سازی SQL محلی برای TASK-031

حساب Windows محلی `IC_Developer` به Login یکپارچهٔ SQL و کاربر دیتابیس `InsuranceClaims_Developer` نگاشت می‌شود. نام کوتاه برای محدودیت ۲۰ کاراکتری حساب محلی Windows است. حساب در هر دو کاتالوگ فقط `CONNECT`، `CREATE TABLE` و مجوزهای لازم روی `dbo` می‌گیرد. این مجوزها ایجاد و تغییر جدول، ایندکس، کلید خارجی، Sequence، خواندن و نوشتن دادهٔ ساختگی و جدول تاریخچهٔ EF Core را پوشش می‌دهند. اجرای Migration کسب‌وکار در فاز مصوب خود انجام می‌شود. [ADR-243](../11-DECISIONS.md#adr-243--مصوبه-تکمیلی-s6-برای-پایگاههای-توسعه-و-آزمون) · [حساب محلی Windows](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.localaccounts/new-localuser) · [مجوز Schema](https://learn.microsoft.com/en-us/sql/t-sql/statements/grant-schema-permissions-transact-sql#remarks)

وارسی دستی مالک در هر دو کاتالوگ با `IC_Developer` موفق و برای Setup پذیرفته شد. دستورهای زیر برای آماده‌سازی یا وارسی مجدد در محیط مجاز هستند. اتصال مستقیم Codex با همین هویت پیش از عملیات وابستهٔ Backend باید احراز شود. [شاهد پذیرش SQL](TASK-031-COMPLETION.md#وارسی-sql-پس-از-آمادهسازی-مالک)

## ۱. پیش‌نمایش با حساب مدیر SQL مالک

در PowerShell ویندوز، با همان حساب مجاز مالک که به Instance محلی وصل می‌شود، از ریشهٔ مخزن اجرا کن. پیش‌نمایش وجود دو مقصد و Loginهای نام‌برده را بررسی می‌کند. اگر حساب هم‌نام SQL یا دیتابیس هم‌نام بدون نشان آماده‌سازی گزارش شد، ابتدا هویت یا مالکیت و استقلال آن را احراز کن.

```powershell
Set-Location -LiteralPath 'C:/Projects/InsuranceClaims'
$sqlcmd = 'C:/Program Files/Microsoft SQL Server/Client SDK/ODBC/170/Tools/Binn/SQLCMD.EXE'
$connection = @('-S', 'lpc:localhost\SQLSERVER2019', '-E', '-N', '-l', '5', '-b', '-X1', '-W', '-s', '|')
$prepare = 'scripts/sql/Prepare-InsuranceClaimsDevelopment.sql'
& $sqlcmd @connection -d master -i $prepare -v 'Apply=0'
if ($LASTEXITCODE -ne 0) { throw 'SQL preview failed. Review the error before provisioning.' }
```

## ۲. ساخت حساب و دو کاتالوگ

پس از پیش‌نمایش موفق، فرمان‌های زیر را در همان PowerShell با دسترسی لازم برای ساخت حساب محلی Windows اجرا کن. در صورت وجود حساب محلی، ابتدا اختصاصی بودن آن برای همین کار را احراز کن. رمز را فقط در Prompt تعاملی وارد کن.

```powershell
$accountName = 'IC_Developer'
$account = Get-LocalUser -Name $accountName -ErrorAction SilentlyContinue
if ($null -eq $account) {
    $accountPassword = Read-Host 'Password for the dedicated local Windows account' -AsSecureString
    try {
        $account = New-LocalUser -Name $accountName -FullName 'InsuranceClaims_Developer' -Password $accountPassword -ErrorAction Stop
    } finally {
        $accountPassword.Dispose()
    }
}
if (!$account.Enabled) { throw 'The dedicated Windows account is disabled.' }
$adminGroup = [System.Security.Principal.SecurityIdentifier]'S-1-5-32-544'
$adminMembership = Get-LocalGroupMember -SID $adminGroup -ErrorAction Stop |
    Where-Object { $_.SID -eq $account.SID }
if ($adminMembership) { throw 'The dedicated Windows account is a local administrator.' }

& $sqlcmd @connection -d master -i $prepare -v 'Apply=1'
if ($LASTEXITCODE -ne 0) { throw 'SQL provisioning stopped. Review its output before retrying.' }
```

اسکریپت فقط Login ویندوزی اختصاصی و دو کاتالوگ مصوب را آماده می‌کند. نام Instance، نسخه، Edition، Shared Memory، مالکیت و تنظیمات تفکیک را بررسی می‌کند. در کاتالوگ تازه، وجود اشیا یا کاربران موروثی موجب توقف پیش از اعطای دسترسی می‌شود. اگر ساخت کاتالوگ موفق شد ولی ثبت نشان آماده‌سازی متوقف شد، اجرای مجدد برای آن نام متوقف می‌شود تا مدیر SQL منشأ و استقلال آن را بررسی کند. [CREATE DATABASE](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-database-transact-sql) · [CREATE LOGIN](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-login-transact-sql)

در حالت `Apply=1`، اسکریپت اعطای مستقیم پیشین `VIEW DEFINITION` را در هر Database از کاربر اختصاصی لغو می‌کند و آن را روی `SCHEMA::[dbo]` اعطا می‌کند. `CONNECT` و `CREATE TABLE` در سطح Database اعطا می‌شوند. اگر اعطای مستقیم پیشین باقی بماند، خطای `51012` تراکنش مجوز همان کاتالوگ را متوقف می‌کند. برای مجوز مؤثر، وارسی حساب توسعه را اجرا کن.

## ۳. وارسی از نشست واقعی حساب توسعه

در PowerShell عادی مالک، با ابزار داخلی `runas.exe` پنجره‌ای جدا با هویت حساب توسعه باز کن. رمز فقط در Prompt محلی Windows وارد می‌شود. [اجرای برنامه با حساب دیگر در Windows](https://learn.microsoft.com/en-us/troubleshoot/windows-client/group-policy/group-policy-not-applied-user-account-runas)

```powershell
& (Join-Path ([Environment]::GetFolderPath('System')) 'runas.exe') /profile "/user:$([Environment]::MachineName)\IC_Developer" 'powershell.exe -NoLogo -NoProfile'
```

برای وارسی مجدد Dev و Test در پنجرهٔ `IC_Developer` این بلوک را اجرا کن. همین بلوک برای احراز اتصال مستقیم Codex در فراخوانی‌ای کاربرد دارد که هویت واقعی فرایند آن از کنترل ابتدای بلوک عبور کند.

```powershell
Set-Location -LiteralPath 'C:\Projects\InsuranceClaims' -ErrorAction Stop
$expectedIdentity = "$([Environment]::MachineName)\IC_Developer"
if ([System.Security.Principal.WindowsIdentity]::GetCurrent().Name -ine $expectedIdentity) {
    throw "Open PowerShell as $expectedIdentity before connecting."
}
$sqlcmd = 'C:/Program Files/Microsoft SQL Server/Client SDK/ODBC/170/Tools/Binn/SQLCMD.EXE'
$connection = @('-S', 'lpc:localhost\SQLSERVER2019', '-E', '-N', '-l', '5', '-b', '-X1', '-W', '-w', '512', '-s', '|')
$verify = 'scripts\sql\Verify-InsuranceClaimsDevelopment.sql'
foreach ($database in 'InsuranceClaims_Dev', 'InsuranceClaims_Test') {
    & $sqlcmd @connection -d $database -i $verify
    $result = $LASTEXITCODE
    "Database=$database ExitCode=$result"
    if ($result -ne 0) { throw "SQL verification failed for $database." }
}
```

ردیف نتیجه و کد خروج هر دو کاتالوگ را ثبت کن. `DatabaseId` و `PeerDatabaseId` باید متمایز و در دو ردیف متقابل باشند. شاهد مالک برای Dev برابر `7/8` و برای Test برابر `8/7` است. در هر دو کاتالوگ `ExitCode=0`، `ONLINE`، سطح سازگاری ۱۵۰ و `MigrationPermissionsVerified=1` لازم‌اند. `IsSysadmin`، `IsDbOwner`، `HasControlServer`، `DatabaseChaining`، `IsTrustworthy`، `InstanceChaining` و `OtherVisibleUserDbAccess` باید `0` باشند. اسکریپت مجوز مؤثر را در نشست هر کاتالوگ و هویت همتا را از فراداده می‌سنجد. [مرجع مجوز مؤثر](https://learn.microsoft.com/en-us/sql/relational-databases/system-functions/sys-fn-my-permissions-transact-sql) · [گزینه‌های sqlcmd](https://learn.microsoft.com/en-us/sql/tools/sqlcmd/sqlcmd-utility) · [تنظیم ownership chaining](https://learn.microsoft.com/en-us/sql/database-engine/configure-windows/cross-db-ownership-chaining-server-configuration-option)

در خطای `51103` چهار ردیف `CheckName` و جزئیات بعدی را همراه کد خروج ثبت کن. `FailureCount=0` یعنی شرط عبور کرده است. در آزمون مجوز لازم، `EffectivePermission=0` یعنی حساب در همان سطح مجوز مؤثر ندارد و `NULL` یعنی SQL نتوانسته ارزیابی معتبر انجام دهد. ردیف‌های `UnexpectedRoleName` و `UnexpectedEffectiveDatabasePermission` دسترسی خارج از محدودهٔ مجاز را مشخص می‌کنند. [ارزیابی مجوز مؤثر در SQL Server 2019](https://learn.microsoft.com/en-us/sql/t-sql/functions/has-perms-by-name-transact-sql?view=sql-server-ver15)
