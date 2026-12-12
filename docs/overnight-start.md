# شروع ناظر تست SQL برای اجرای شبانه

این ناظر فقط یک کار می‌کند: وقتی فایل درخواست ساخته شود، دقیقاً `scripts\Test-SqlIntegration.ps1` را اجرا می‌کند. هیچ دستور دیگری اجرا نمی‌کند و پارامتری برای اجرای دستور دلخواه ندارد. اگر حساب جاری `IC_Developer` نباشد، خودش را متوقف می‌کند.

## پیش از خواب (در ترمینال IC_Developer)

۱. یک ترمینال PowerShell با حساب `IC_Developer` باز کنید.

۲. این دو دستور را اجرا کنید:

```powershell
cd E:\InsuranceClaims\InsuranceClaims\InsuranceClaims
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Watch-SqlTests.ps1 -DotnetRoot E:\dotnet403
```

۳. پنجره را باز بگذارید. ناظر هر ۵ ثانیه فایل `.overnight\watcher-alive.txt` را تازه می‌کند.

## فایل‌های تبادل (پوشه `.overnight`، خارج از Git)

| فایل | معنی |
| --- | --- |
| `sql-request.flag` | Claude می‌سازد؛ ناظر پیش از اجرا حذفش می‌کند |
| `sql-result.txt` | خروجی کامل آخرین اجرا |
| `sql-result.done` | خلاصه یک‌خطی: total / failed / skipped / exit / زمان |
| `watcher-alive.txt` | نشانه زنده بودن ناظر |
| `stop.flag` | با ساخته شدن آن، ناظر خارج می‌شود |

## توقف دستی

```powershell
New-Item -ItemType File -Force E:\InsuranceClaims\InsuranceClaims\InsuranceClaims\.overnight\stop.flag
```

## نکته

حساب `IC_Developer` باید به پوشه مخزن دسترسی خواندن و نوشتن داشته باشد (برای ساخت `.overnight`). اگر خطای دسترسی دیدید، همان را به Claude نگویید؛ فقط پوشه `.overnight` را خودتان بسازید و دسترسی نوشتن بدهید.
