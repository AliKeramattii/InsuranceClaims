# آماده‌سازی SQL Server 2022 Express برای توسعه و آزمون (TASK-032)

این راهنما محیط محلی مصوب [ADR-248](../11-DECISIONS.md#adr-248--انحراف-محیط-توسعه-sql-server-2022-express) را آماده می‌کند: Instance ‏`SQLEXPRESS` با دو پایگاه `InsuranceClaims_Dev` و `InsuranceClaims_Test` در سطح سازگاری ۱۵۰. دستورها از ریشه مخزن اجرا می‌شوند. اسکریپت‌ها هنوز روی این Instance اجرا نشده‌اند و خروجی‌های زیر خروجی **مورد انتظار** هستند.

## تغییراتی که روی رایانه ایجاد می‌شود

| تغییر | جزئیات |
| --- | --- |
| حساب Windows محلی | `IC_Developer`، فقط عضو گروه Users. |
| گواهی سرور | خودامضا برای `localhost` و نام رایانه، دو ساله، کلید خصوصی غیرقابل Export. بخش عمومی به `LocalMachine\Root` افزوده می‌شود. |
| تنظیم Instance | استفاده از همان گواهی و **یک بار راه‌اندازی مجدد** سرویس `MSSQL$SQLEXPRESS`. اتصال‌های باز سایر برنامه‌ها قطع می‌شوند. |
| SQL | Login ویندوزی `IC_Developer`، دو پایگاه و کاربر `InsuranceClaims_Developer`. |

گواهی لازم است، چون Instance گواهی تنظیم‌شده‌ای ندارد و اتصال پروژه رمزنگاری همراه با اعتبارسنجی گواهی را الزام می‌کند.

## مجوزهای حساب توسعه

در هر دو پایگاه فقط `CONNECT` و `CREATE TABLE` در سطح پایگاه و `ALTER`، `SELECT`، `INSERT`، `UPDATE`، `DELETE`، `REFERENCES` و `VIEW DEFINITION` روی Schema ‏`dbo` اعطا می‌شوند. این مجموعه Migration و تست را پوشش می‌دهد؛ بنابراین `db_owner` حتی روی Test داده نمی‌شود. `sysadmin` و هر نقش سرور دیگر نیز داده نمی‌شود.

## ۱. آماده‌سازی (یک بار، PowerShell با Run as administrator)

حساب اجراکننده باید روی Instance نقش `sysadmin` داشته باشد. اسکریپت پیش از هر تغییر این شرط را بررسی می‌کند.

```powershell
Set-Location -LiteralPath 'E:\InsuranceClaims\InsuranceClaims\InsuranceClaims'
powershell -ExecutionPolicy Bypass -File scripts\Setup-LocalSqlExpress.ps1
```

در نخستین اجرا رمز حساب تازه پرسیده می‌شود. رمز در هیچ فایلی ذخیره نمی‌شود. خروجی مورد انتظار:

```text
=== 1/6 Preflight (read-only)
OK: lpc:localhost\SQLEXPRESS, version 16, setup account is sysadmin.
=== 2/6 Local Windows user IC_Developer
Created IC_Developer.
OK: IC_Developer is a standard user.
=== 3/6 Server certificate
OK: certificate <thumbprint>, valid until <date>.
=== 4/6 Configure the instance and restart it
OK: MSSQL$SQLEXPRESS restarted.
=== 5/6 Verify an encrypted, validated connection
OK: connection is encrypted and the certificate is trusted.
=== 6/6 Databases, login and permissions (preview, then apply)
  (preview)  InsuranceClaims_Dev|Missing|NULL ... Mode = Preview
  (apply)    InsuranceClaims_Dev|150|Prepared
             InsuranceClaims_Test|150|Prepared
SETUP COMPLETE. Next: verify and run the tests as IC_Developer (docs\tasks\TASK-032-SQL-SETUP.md).
```

## ۲. باز کردن ترمینال `IC_Developer`

از یک PowerShell عادی:

```powershell
runas /profile /user:$env:COMPUTERNAME\IC_Developer "powershell.exe -NoLogo"
```

رمز را وارد کنید (هنگام تایپ نمایش داده نمی‌شود). در پنجره تازه:

```powershell
Set-Location -LiteralPath 'E:\InsuranceClaims\InsuranceClaims\InsuranceClaims'
whoami
```

خروجی مورد انتظار: `<نام رایانه>\ic_developer`.

## ۳. وارسی مجوزها (پنجره `IC_Developer`)

```powershell
foreach ($db in 'InsuranceClaims_Dev', 'InsuranceClaims_Test') {
    sqlcmd -S lpc:localhost\SQLEXPRESS -E -N -b -X1 -W -w 512 -s '|' -d $db -i scripts\sql\Verify-InsuranceClaimsDevelopment.sql
    "$db ExitCode=$LASTEXITCODE"
}
```

خروجی مورد انتظار برای هر پایگاه یک ردیف و `ExitCode=0` است. در ردیف: `CompatibilityLevel=150`، `MigrationPermissionsVerified=1` و `IsSysadmin`، `IsDbOwner`، `HasControlServer`، `DatabaseChaining`، `IsTrustworthy`، `InstanceChaining` و `OtherVisibleUserDbAccess` برابر `0`. معنای خطاها در [راهنمای TASK-031](TASK-031-SQL-SETUP.md#۳-وارسی-از-نشست-واقعی-حساب-توسعه) آمده است.

## ۴. تست‌های Integration (پنجره `IC_Developer`)

```powershell
powershell -ExecutionPolicy Bypass -File scripts\Test-SqlIntegration.ps1 -DotnetRoot E:\dotnet403
```

اسکریپت Instance را تشخیص می‌دهد. نخستین اجرا بسته‌ها را از NuGet دریافت می‌کند. خروجی مورد انتظار:

```text
SQL Server: lpc:localhost\SQLEXPRESS
...
Test run summary: Passed!
  total: 23
  failed: 0
  succeeded: 23
  skipped: 0
```

## برگشت تغییرات

در PowerShell با دسترسی Admin، مقدار `Certificate` در کلید `HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQLServer\SuperSocketNetLib` را خالی و سرویس را Restart کنید؛ سپس گواهی با نام `InsuranceClaims local SQL Server` را از `LocalMachine\My` و `LocalMachine\Root` حذف کنید. حذف پایگاه‌ها و حساب با تصمیم جداگانه مالک است.
