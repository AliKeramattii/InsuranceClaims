# اجرای محلی و تست‌ها — Windows

SDK پروژه طبق ZIP `global.json` برابر 10.0.403 و rollForward غیرفعال است. مالک نسخه را در `C:\Program Files\dotnet` نصب دارد؛ E: در حساب IC_Developer موجود نیست. مسئول Backend مسیر SDK سیستم خودش و Instance/حساب محدود مجاز را جدا احراز کند. از نصب دوباره غیرضروری خودداری شود. دستورها از ریشه Repository واقعی و checkout مشخص اجرا شوند.

## هر نفر: Build و تست عادی
```powershell
 git status --short --branch
 git rev-parse HEAD
 dotnet --version
 dotnet restore InsuranceClaims.slnx --locked-mode
 dotnet build InsuranceClaims.slnx -c Release --no-restore
 dotnet test --solution InsuranceClaims.slnx -c Release --no-restore --no-progress
```
اگر PATH ناقص است از `& 'C:\Program Files\dotnet\dotnet.exe' --version` استفاده کنید یا فقط برای همان نشست PATH و DOTNET_ROOT صحیح را تنظیم کنید. بعد از هر دستور exit را بررسی کنید؛ اگر Build ناموفق است تست/Publish را به عنوان موفق گزارش نکنید. SQL Skip در مجموعه معمول مستقل است. نسخه واقعی global.json جدید مقدم است.

## SQL با حساب محدود
اگر هنوز در آن حساب نیستید:
```powershell
 & 'C:\Windows\System32\runas.exe' /user:LAPTOP-4DT5O08R\IC_Developer 'C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe -NoProfile -NoExit'
```
رمز را فقط در Prompt سیستم وارد کنید؛ رمز افشاشده قبلی را تغییر دهید. در پنجره جدید:
```powershell
 & 'C:\Windows\System32\whoami.exe'
 Set-ExecutionPolicy -Scope Process -ExecutionPolicy RemoteSigned -Force
 cd C:\Projects\InsuranceClaims
 & 'C:\Program Files\dotnet\dotnet.exe' --version
```
اگر MachinePolicy/UserPolicy محدود است دور نزنید. ابتدا Logهای سه اجرای تجمیعی ناموفق را با Codex بررسی کنید؛ اجرای مجدد بی‌دلیل نکنید:
```powershell
 Get-Content .\artifacts\accelerated\ui-integrated-sql.log -Tail 80
 Get-Content .\artifacts\accelerated\ui-browser-sql.log -Tail 80
 Get-Content .\artifacts\accelerated\track-b-sql.log -Tail 80
```
Logها محلی‌اند؛ پیش از ارسال حذف Secrets/PII. پس از رفع علت، از checkout معتبر و ثابت (اگر Worktree دیگری است به مسیر واقعی آن بروید)، فقط Test DB و Instance تأییدشده:
```powershell
 .\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLEXPRESS' -DotnetRoot 'C:\Program Files\dotnet'
```
اسکریپت نسخه جاری باید بررسی شود و DB `InsuranceClaims_Test` با احراز Windows و TLS معتبر هدف باشد. Test SQL روی Dev یا DB کارفرما اجرا نشود. دو اجرای هم‌زمان روی Test ممنوع؛ اگر Watcher فعال است پس از پایان کار جاری متوقف کنید. در صورت استفاده از Watcher، مالک نسخه بازبینی‌شده را در حساب IC_Developer و checkout ثابت راه بیندازد، مقصد را صریح ثابت کند و تنها درخواست اجرای تست تعریف‌شده را بپذیرد؛ نسخه قدیمی که auto-detect یا heartbeat بی‌نتیجه دارد اصلاح/احراز شود. هیچ رمز، تغییر ACL، sysadmin، غیرفعال کردن TLS یا اجرای فرمان آزاد با حساب دیگر.

## Dev DB و مرورگر
اگر محیط قبلاً آماده است Bootstrap را تکرار نکنید. برای اولین setup یا Migration لازم پس از اطلاع مسئول Backend، SQL مقصد Dev تأیید شود و `docs/PROJECT_SETUP.md` را ببینید. نسخه موجود اسکریپت:
```powershell
 .\scripts\Invoke-DevSetup.ps1 -Step Secrets -Server 'lpc:localhost\SQLEXPRESS' -DotnetRoot 'C:\Program Files\dotnet'
 .\scripts\Invoke-DevSetup.ps1 -Step Migrate -Server 'lpc:localhost\SQLEXPRESS' -DotnetRoot 'C:\Program Files\dotnet'
```
Secrets فقط هنگام setup لازم، از مقادیر موجود محافظت شود؛ Bootstrap فقط بار اول با داده ساختگی. در صورت نبود dev cert، مالک در حساب موردنظر پس از بررسی `dotnet dev-certs https --trust` اجرا کند. Dev App:
```powershell
 .\scripts\Start-DevApp.ps1 -DotnetRoot 'C:\Program Files\dotnet' -TestBrands
```
`https://localhost:7443/sign-in`، `/b/test-a/sign-in` و `/b/test-b/sign-in`؛ حساب نرم‌افزار آزمایشی، OTP کنسول فقط Dev. TestBrands به خودی خود دو عضویت واقعی ایجاد نمی‌کند. مسئول Backend Fixture ساختگی قابل تکرار برای دو Tenant/عضویت و نقش‌های Broker/Operator/Assessor/Insurer آماده کند. برای دو محیط روی دو رایانه هرکدام DB محلی جدا؛ اگر روی یک رایانه‌اند، اجرای مشترک SQL سریالی و Host/port و Dev DB هماهنگ شود.

## Smoke حداقلی نسخه یکپارچه (مالک، با کمک Playwright)
- ورود/OTP، تغییر زمینه/دو برند، خروج، منع دسترسی به داده Tenant دیگر.
- اعضا: list/add/roles/deactivate و خطای 412؛ منع افزایش اختیار و عضو Tenant دیگر.
- پیش‌نویس، ثبت با داده معتبر، رد خودرو سوم/زمان آینده، پیوست خصوصی و منع دریافت نامجاز.
- اپراتور و درخواست مدرک، عرضه و پذیرش ارزیاب، گزارش، بیمه‌گر و پاسخ تا آخرین مرحله پیاده‌شده.
- دو پذیرش هم‌زمان فقط یک برنده؛ پرداخت معتبر فقط یک اثر و خاتمه با blocker ممنوع؛ در نبود گیت، مسیر وابسته واقعاً مسدود باشد.
- RTL و موبایل/دسکتاپ، خطای 401/403/404/412، loading/empty. Mock و Host واقعی جدا گزارش شوند.

## Publish (مالک پس از Merge)
```powershell
 dotnet publish src/Web/InsuranceClaims.Host/InsuranceClaims.Host.csproj -c Release --no-restore -o artifacts/release-preview
```
این مسیر خروجی محلی است، نه commit. قبل از تحویل، نبود راز و داده مشتری، خاموش بودن Dev providers در Production، Migration و راهنمای پیکربندی را بررسی کنید. اجرای Production با سرویس‌های ناقص ممنوع؛ بسته همراه SHA، محدوده، تست واقعی و موارد باز.
