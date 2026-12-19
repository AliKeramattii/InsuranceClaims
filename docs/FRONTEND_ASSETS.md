# فهرست دارایی‌های Frontend

## FE-06

- مراجع [آمادگی خاتمه](../references/CASE/UI-CASE-020-broker-desktop-ST-01-target-v01.png) و [تأیید خاتمه](../references/CASE/UI-CASE-021-broker-desktop-ST-01-target-v01.png) از فایل‌های افزوده‌شده توسط مالک در فضای پروژه‌اند. کاربرد آن‌ها مرجع داخلی چیدمان کارت، موانع و گفت‌وگوست. مجوز انتشار عمومی تصاویر مرجع در مدارک موجود ثبت نشده است.
- رابط اجرایی از Vazirmatn، Industrial، آیکون بستن و اجزای محلی گفت‌وگو، احراز تازه و بارگذاری فایل استفاده می‌کند. [۱۶ تصویر آزمون](screenshots/fe-06) با Playwright، Host واقعی و پاسخ‌های ساختگی تهیه شده‌اند. نام‌ها نوع نما، مسیر نصب و اندازهٔ viewport را نشان می‌دهند. ارتفاع تصاویر کامل صفحه ممکن است از viewport بیشتر باشد.

## FE-05

| دارایی | منشأ و کاربرد |
| --- | --- |
| [مرجع اپراتور بیمه‌گر](../references/DASH/UI-DASH-008-ico-desktop-ST-01-target-v01.png) | تصویر مالک برای سلسله‌مراتب داشبورد و جدول صف ارجاع. |
| [مرجع پروندهٔ کارگزاری](../references/CASE/UI-CASE-004-broker-desktop-ST-01-target-v01.png) | تصویر مالک برای تب‌های پرونده، درخواست‌های مستقل و تاریخچه. |
| [تصاویر FE-05](screenshots/fe-05) | Chromium روی Host واقعی با پاسخ‌های ساختگی برای آزمون رابط، در ۳۶۰×۸۰۰، ۳۹۰×۸۴۴، ۷۶۸×۱۰۲۴ و ۱۴۴۰×۱۰۲۴ در ریشه و پیشوند. |

رابط از پوسته، قلم Vazirmatn و آیکن‌های داخلی سامانه استفاده می‌کند.

## FE-04

| دارایی | منشأ و کاربرد |
| --- | --- |
| [مرجع داشبورد ارزیاب](../references/DASH/UI-DASH-006-assessor-desktop-ST-01-target-v01.png) | تصویر افزوده‌شده توسط مالک. الگوی عرضه‌ها، مهلت و صف تخصیص در طراحی استفاده شد. |
| [شماتیک خودرو](../src/Web/InsuranceClaims.Client/Assessments/VehicleDamageGuide.razor) | هندسه SVG تألیفی همین پروژه با پنج نما. دکمه‌های HTML و چک‌لیست همگام، با صفحه‌کلید، اشاره‌گر و لمس. نام ناحیه‌ها در شرح گزارش ثبت می‌شود. |
| [تصاویر آزمون](screenshots/fe-04) | Chromium روی Host واقعی با پاسخ‌های مصنوعی برای رابط و فرمان‌ها. اندازه‌ها ۳۶۰×۸۰۰، ۳۹۰×۸۴۴، ۷۶۸×۱۰۲۴ و ۱۴۴۰×۱۰۲۴ در ریشه و `/insuranceclaims`. |

پوسته Industrial، آیکن‌های داخلی، توکن‌های طراحی و Vazirmatn موجود بازاستفاده شدند.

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

## FE-03

| دارایی | منشأ و کاربرد |
|---|---|
| [فهرست](../references/CASE/UI-CASE-001-broker-desktop-ST-01-target-v02.png)، [نشانی](../references/CASE/UI-CASE-006-broker-desktop-ST-01-target-v01.png)، [بررسی](../references/CASE/UI-CASE-012-operator-desktop-ST-01-target-v01.png)، [مقایسه](../references/CASE/UI-CASE-014-operator-desktop-ST-01-target-v01.png) | مراجع طراحی ارائه‌شده توسط مالک برای ثبت در مخزن پروژه. نمونه‌های منتخب فاقد شمارهٔ تماس یا پلاک قابل مشاهده‌اند. مجوز انتشار مستقل یا استفادهٔ بیرون از پروژه احراز نشده است. |
| [synthetic.png](../tests/InsuranceClaims.Integration.Tests/Browser/synthetic.png) | تصویر هندسی داخلی ساخته‌شده برای آزمون بارگذاری و پیش‌نمایش، بدون دادهٔ شخصی و وابستگی خارجی. فقط در آزمون مرورگر کپی می‌شود. |
| [تصاویر نماینده](screenshots/fe-03) | Chromium روی Host واقعی با پاسخ‌های فقط‌خواندنیِ آزمون و شناسه‌ها و محتوای مصنوعی. تصاویر کامل در `artifacts/fe-03/` شامل ریشه و `/insuranceclaims` در چهار viewport هستند. |

رابط پرونده از Vazirmatn، اجزای پوسته و توکن‌های Industrial استفاده می‌کند. پیش‌نمایش مدارک از مسیر خصوصی و ممیزی‌شدهٔ همان پرونده دریافت می‌شود. URL موقت PDF در مرورگر همان نشست ایجاد و با بستن پیش‌نمایش آزاد می‌شود.
