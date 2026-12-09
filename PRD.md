# PRD — InsuranceClaims (سامانه ارزیابی خسارت)

این سند خلاصه اجرایی نیازمندی‌های محصول است و جایگزین خطوط مبنا نیست. در تعارض، [Requirements Baseline V1.0](docs/14-REQUIREMENTS_BASELINE.md)، [Architecture Baseline](docs/22-ARCHITECTURE_BASELINE.md) با [اصلاحیه V1.1](docs/22-ARCHITECTURE_BASELINE_AMENDMENT_V1.1.md)، [Database Baseline](docs/29-DATABASE_BASELINE.md)، [Technology Baseline](docs/30-TECHNOLOGY_BASELINE.md) و [دفتر تصمیم‌ها](docs/11-DECISIONS.md) مرجع‌اند.

## ۱. مسئله و هدف

کارگزاری‌های بیمه پرونده خسارت تصادف رانندگی را از ثبت اولیه تا ارزیابی، ارجاع به بیمه‌گر، ثبت پرداخت‌های انجام‌شده در خارج از سامانه و خاتمه پیگیری می‌کنند. سامانه فارسی، RTL و چندمستأجری است و یک Codebase با ظاهر قابل تنظیم برای هر کارگزاری دارد. [نمای کلی](docs/01-PRODUCT_OVERVIEW.md)

سامانه درباره استحقاق، پوشش، مبلغ قانونی یا کفایت مدارک تصمیم خودکار نمی‌گیرد و پول جابه‌جا نمی‌کند؛ تصمیم انسان مجاز و پرداخت خارجی را نسخه‌دار ثبت و مانده/مازاد را مشتق می‌کند.

## ۲. کاربران و نقش‌ها

Platform Super Admin، Brokerage Admin، Broker، Operator، Assessor، Insurance Company Admin، Insurance Claims Operator و کاربران شخصی (Injured Party، At-Fault Party، Injured Person، Authorized Representative). حساب فردی پایدار با عضویت مستقل در چند سازمان؛ دسترسی شخصی به پرونده مستقل از عضویت سازمانی است. [نقش‌ها و مجوزها](docs/04-ROLES_PERMISSIONS.md)

## ۳. دامنه V1

| حوزه | خلاصه نیازمندی | مرجع |
| --- | --- | --- |
| ثبت حادثه | حداقل داده ADR-056: کارگزاری مقصد، موبایل ثبت‌کننده، نوع حادثه و خسارت، زمان غیرآینده، مدل هر خودروی درگیر، موقعیت نقشه یا نشانی دستی. حداکثر دو خودرو، چند مصدوم. | FR، ADR-056 |
| پرونده و تکرار | یک پرونده اصلی برای هر حادثه در هر کارگزاری؛ تشخیص تکرار فقط درون همان Tenant؛ ادغام بین Tenantها ممنوع. | BR، ADR-021 |
| مدارک | درخواست مدرک چندقلمی با وضعیت مستقل هر قلم؛ نسخه‌بندی فایل؛ دسترسی خصوصی و مستقل از URL. | [وضعیت‌ها](docs/06-STATE_MACHINES.md) |
| ارزیابی | عرضه به ارزیاب‌های واجد شرایط همان کارگزاری؛ اولین پذیرش معتبر اتمیک؛ یک نوبت فعال؛ عرضه پیش‌فرض ۲۴ ساعت؛ گزارش ساختاریافته نسخه‌دار. | ASM |
| درخواست خسارت | درخواست مستقل برای هر بیمه‌گر/پوشش/نوع خسارت؛ پاسخ بیمه‌گر (پذیرش، اصلاح، ارزیابی مجدد، رد قابل اصلاح، رد نهایی)؛ بیمه‌گر فقط درخواست‌های خودش را می‌بیند. | CLM |
| مالی | مبلغ مصوب نسخه‌دار، چند پرداخت، مانده و مازاد مستقل برای هر گیرنده؛ ریال در ذخیره، تومان در نمایش؛ اصلاح/ابطال فقط سازمان ثبت‌کننده یا Super Admin (REV-019). | Q-016/017/024/051 |
| اعتراض و خاتمه | اعتراض ساده Open/Closed؛ خاتمه دستی با رفع همه موانع و احراز تازه؛ بازگشایی با دلیل. | BR-065، ADR-063/067 |
| هویت و امنیت | کاربر عادی: موبایل + OTP؛ کارکنان: رمز + OTP پیامکی + CAPTCHA؛ نشست سمت سرور با Cookie هم‌مبدأ؛ Default Deny. | ADR-087، [امنیت](docs/17-TENANT_IDENTITY_SECURITY_ARCHITECTURE.md) |
| پلتفرم | White Label نسخه‌دار، تقویم شمسی و ارقام فارسی، Audit append-only، Outbox، گزارش‌های مجاز. | [برند](docs/12-BRANDING_REQUIREMENTS.md) |

خارج از دامنه V1: درگاه پرداخت و تسویه بانکی، حسابداری، بیش از دو خودرو، اپلیکیشن Native و PWA آفلاین، ادغام بین Tenantها.

## ۴. نیازمندی‌های غیرعملکردی

RTL و Responsive، دسترسی صفحه‌کلید، زمان UTC با نمایش شمسی و منطقه Asia/Tehran، مبالغ بدون Float، Tenant isolation در Backend، ممیزی اقدامات حساس، Problem Details کم‌افشا، OpenAPI. [NFR](docs/08-NON_FUNCTIONAL_REQUIREMENTS.md) · [معیارهای پذیرش](docs/09-ACCEPTANCE_CRITERIA.md)

## ۵. معماری و فناوری

ASP.NET Core / .NET 10، Modular Monolith با Vertical Slice و ده ماژول (IAM، ORG، CASE، DOC، ASM، CLM، CFG، NTF، AUD، RPT)، EF Core 10 روی SQL Server (Shared Database / Shared Schema)، REST/OpenAPI، Blazor Web App با Interactive WebAssembly هم‌مبدأ، xUnit v3 روی Microsoft.Testing.Platform.

## ۶. معیار موفقیت تحویل جاری

تحویل MVP طبق [ADR-249](docs/11-DECISIONS.md#adr-249--دامنه-تحویل-mvp-تا-۲۰۲۶-۱۲-۱۳): جریان سرتاسری ثبت تا خاتمه برای همه نقش‌های اصلی، با تست خودکار روی SQL Server واقعی و رابط فارسی. [برنامه](PLAN.md#برنامه-تحویل-mvp-تا-۲۰۲۶-۱۲-۱۳)
