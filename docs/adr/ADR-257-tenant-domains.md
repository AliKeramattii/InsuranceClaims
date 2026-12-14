# ADR-257 — استقرار White Label کارگزاری در V1

در V1 تیم استقرار محصول سامانه را برای کارگزاری نصب و پیکربندی می‌کند. نشانی می‌تواند مسیر نصب مانند `https://exampleA.com/insuranceclaims` و `https://exampleB.ir/insuranceclaims` یا زیردامنه مانند `https://claims.exampleA.com` باشد. ثبت و فعال‌سازی خودکار توسط کارگزاری، DNS TXT Verification و صدور خودکار گواهی TLS خارج از V1 هستند. مسیر `/b/{key}/sign-in` روی دامنه مشترک معتبر برقرار است. این تصمیم بخش نشانی در [ADR-024](../11-DECISIONS.md#adr-024--نشانی-اختصاصی-و-برند-v1) را اصلاح می‌کند.

هر نام DNS کامل به‌صورت ASCII/IDNA کوچک و بدون نقطه انتهایی در `dbo.Org_TenantDomain` به یک `TenantId` متصل می‌شود. کلید اصلی نام، حتی برای نگاشت غیرفعال، یکتا است. زیر‌دامنه‌ها و دامنه‌های اختصاصی جداگانه ثبت می‌شوند. دامنه ناشناخته، نگاشت غیرفعال و سازمان غیر‌فعال مقصد ندارند. برند `/sign-in` از همان سازمان و رنگ منتشرشده آن می‌آید. دامنه صرفاً مقصد عمومی را تعیین می‌کند و مجوز منابع خصوصی همچنان مستقل است.

اتصال مستقیم به تنظیم SNI روی نقطه پایانی HTTPS در Kestrel نیاز دارد. نام TLS SNI و Host دامنه کارگزاری باید یکسان باشند. برای یک Reverse Proxy، `TenantRouting__ProxyHost` را به Host داخلی و `TenantRouting__TrustedProxies__0` را به IP دقیق پراکسی تنظیم کنید. پراکسی باید Host عمومی را با TLS تطبیق دهد، هدرهای ارسالی کاربر را پاک کند، Host داخلی ثابت بفرستد و فقط یک `X-Forwarded-Host` و `X-Forwarded-Proto: https` را خودش بسازد. اتصال به ورودی داخلی باید محدود به پراکسی باشد و پردازش عمومی Forwarded Headers خاموش بماند. `TenantRouting__SharedHosts` فهرست نام‌های دقیق مشترک با جداکننده `;` است. نام داخلی پراکسی و نام مشترک برای کارگزاری ثبت نمی‌شوند. [راهنمای پراکسی ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0) · [تنظیم SNI در Kestrel](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/endpoints?view=aspnetcore-10.0#sni-in-configuration)

## فرایند کنترل‌شدهٔ استقرار

1. مدیر سراسریِ مجاز برای استقرار، عضو گروه محلی ویندوز `InsuranceClaims Deployment Administrators` است. تیم استقرار عضویت گروه و دسترسی نوشتن به پوشهٔ نصب را با تنظیمات سیستم‌عامل اداره می‌کند. فرمان محلی `dotnet InsuranceClaims.Host.dll manage-tenant-domain` از پوشهٔ نصب و در ترمینال تعاملی اجرا می‌شود و نام DB مقصد را تأیید می‌کند. گزینهٔ `register` دامنه را برای Tenant فعال کارگزاری به‌صورت غیرفعال ثبت می‌کند و `inspect` نسخهٔ رکورد را نشان می‌دهد. API کارگزاری مشاهده و غیرفعال‌سازی دامنهٔ همان Tenant را ارائه می‌دهد.
2. مسئول استقرار تنظیم دامنه در ورودی، پاسخ HTTPS با گواهی معتبر نام عمومی، و رسیدن درخواست با Host و مسیر کامل به Backend را بررسی می‌کند. پیش از فعال‌سازی، درخواست HTTPS به `{PathBase}/api/auth/antiforgery` برای نگاشت غیرفعال باید پاسخ `tenant_host_unavailable` از Backend بگیرد. برای مسیر نصب نامعتبر پاسخ `deployment_path_unavailable` است. HTTP ورودی باید در لبه به HTTPS هدایت یا مسدود شود.
3. پس از تأیید، مسئول استقرار رکورد زیر را در `appsettings.json` محافظت‌شدهٔ کنار اسمبلی منتشرشده ثبت می‌کند. شناسهٔ `Reference` به ثبت تغییر استقرار ارجاع می‌دهد. گزینهٔ `activate` تطابق دامنه، Tenant، نسخهٔ غیرفعال، مسیر نصب و سه تأیید را بررسی می‌کند و فعال‌سازی و ممیزی را در یک تراکنش ثبت می‌کند. تغییر نسخه پس از غیرفعال‌سازی به تأیید تازه نیاز دارد.

```json
{
  "TenantDeployment": {
    "Approvals": {
      "examplea.com": {
        "TenantId": "c00cd6a7-366b-40dc-89b9-7b1966d99014",
        "PathBase": "/insuranceclaims",
        "Version": "AAAAAAAAB8Q",
        "Reference": "29e167c6-4cc2-4e61-bca7-13eb693c69a5",
        "DomainChecked": true,
        "HttpsChecked": true,
        "RoutingChecked": true
      }
    }
  }
}
```

`TenantRouting__PathBase` برای هر نصب یک مقدار ثابت دارد. مقدار خالی نصب در ریشه و `/insuranceclaims` نصب در مسیر را تعیین می‌کند. پراکسی باید مسیر کامل را سالم ارسال کند. مقدارهای پیشوند در هدرهای درخواست در مسیریابی کاربردی ندارند. APIها، ورود، نشست و CSRF زیر همان پیشوند در دسترس‌اند. کوکی‌های `__Host-` با `Path=/` و خصیصه‌های Secure، HttpOnly و SameSite فعلی کار می‌کنند. یک نصب برنامه در هر Origin پشتیبانی می‌شود و نشست‌ها همچنان به Tenant مقصد مقیدند.

در مرحلهٔ Frontend، `<base href>`، فراخوانی API و CSRF، پیوندهای ورود و خروج، لوگو و دارایی‌ها باید بر مبنای مسیر نصب و همان Origin ساخته شوند. در میزبان مشترک، پیشوند `/b/{key}` برای مسیرهای شخصی بعد از مسیر نصب می‌آید.
