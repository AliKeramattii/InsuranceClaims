# فهرست دارایی‌های Frontend

| دارایی و مسیر | منبع و مجوز | کاربرد |
|---|---|---|
| [Vazirmatn.woff2](../src/Web/InsuranceClaims.Host/wwwroot/fonts/Vazirmatn.woff2) | Vazirmatn 33.003، SIL OFL 1.1؛ [متن مجوز](../src/Web/InsuranceClaims.Host/wwwroot/fonts/OFL.txt) | قلم فارسی متغیر و محلی تمام صفحه‌ها |
| [Icon.razor](../src/Web/InsuranceClaims.Client/Components/Icon.razor) | SVG خطی بومی پروژه، دارایی داخلی | آیکن پوسته، وضعیت و کنترل؛ نام دسترس‌پذیر از متن یا خود کنترل |
| [favicon.svg](../src/Web/InsuranceClaims.Host/wwwroot/favicon.svg) | SVG ساخته‌شده در FE-01 بر پایهٔ Shield داخلی، دارایی داخلی | تب مرورگر در نبود لوگوی پیکربندی‌شده؛ رنگ‌های Industrial |
| [test-a.svg](../src/Web/InsuranceClaims.Host/wwwroot/brands/test-a.svg)، [test-b.svg](../src/Web/InsuranceClaims.Host/wwwroot/brands/test-b.svg) | دارایی‌های مصنوعی موجود پروژه، استفادهٔ آزمایشی | آزمون دو برند مستقل و مسیر لوگو در استقرار روی پیشوند |
| [BrandMark.razor](../src/Web/InsuranceClaims.Client/Components/BrandMark.razor) | پیاده‌سازی داخلی؛ لوگوی واقعی طبق اجازهٔ صاحب نشان و تنظیمات استقرار | نمایش نام، تصویر محلی یا Shield؛ رنگ معتبر منتشرشده از Backend |
| `references/` | ۸۱ مرجع طراحی موجود محلی؛ مجوز توزیع جداگانه بررسی می‌شود | مرجع طراحی در برنامهٔ تکمیل؛ محتوای اجرایی یا دارایی منتشرشدهٔ Host نیستند |

در FE-01 قلم و آیکن و نشان‌های آزمایشی موجود بازاستفاده شدند. favicon از SVG داخلی ایجاد شد. دارایی بیرونی تازه دریافت نشد. شماتیک تعاملی خودرو و پلاک طبق قرارداد کارکردی در FE-04 و FE-03 تعریف شده‌اند.

در FE-02 فرم‌های ورود و مدیریت از قلم Vazirmatn و آیکن‌های داخلی بازاستفاده می‌کنند. نمونهٔ رنگ برند با CSS و `BrandSettings.ColorVariables` از تنظیمات معتبر ساخته می‌شود. لوگوی واقعی از مسیر محلی پیکربندی استقرار و مجوز صاحب نشان می‌آید.
