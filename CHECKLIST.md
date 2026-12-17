# CHECKLIST — تحویل اولیه

برنامهٔ جاری Frontend و مرور وابستگی هر بسته در [برنامهٔ تکمیل](FRONTEND_COMPLETION_PLAN.md) و نتیجهٔ FE-01 در [تحویل Frontend](docs/handoff/frontend.md) نگهداری می‌شوند. ردیف‌های P0/P1 زیر سابقهٔ تحویل اولیه‌اند.
وضعیت شروع بر اساس شواهد ارسالی، نه بررسی زنده؛ این چک‌لیست درصد وزنی تاریخی را جایگزین محاسبات گذشته نمی‌کند. علی پس از ادغام آن را به‌روز کند.

وضعیت‌ها: `TODO`، `IN PROGRESS`، `CONTRACT_READY`، `API_READY`، `UI_READY`، `INTEGRATED`، `VERIFIED`، `BLOCKED`، `NOT EVALUATED`، `DEFERRED FOR DELIVERY`. وضعیت هر ستون مستقل است؛ VERIFIED فقط بر اساس شاهد. P0 اولویت؛ P1 دامنه کامل V1 و بدهی تحویل اولیه.

| ID | قابلیت | Backend (عاطفه) | Frontend (علی) | شاهد/مانع/اقدام |
|---|---|---|---|---|
| P0-01 | ورود، عضویت، برند و اعضا | بخشی آماده؛ API اعضا طبق ZIP | IN PROGRESS | 438 PASS؛ SQL 240 Skip؛ UI/Track B احراز ادغام نشده |
| P0-02 | ثبت، طرفین، خودرو، بیمه، فایل | IN PROGRESS | IN PROGRESS | ثبت و پیوست موجود. حذف جایگاه خودروی مرتبط تا اصلاح ارجاع طرفین رد می‌شود. SQL در انتظار حساب محدود |
| P0-03 | بررسی، مدرک، تکراری | IN PROGRESS | IN PROGRESS | مجوز جاری دکمه‌ها از API، تاریخچهٔ پرونده و تست Client. گردش پاسخ مدرک و مرورگر احرازشده باز |
| P0-04 | ارزیابی | IN PROGRESS | NOT EVALUATED | عرضه، پذیرش و گزارش موجودند. عرضهٔ مجدد مالی از نسخهٔ تأییدشده اضافه شد. SQL و Q-063 باز |
| P0-05 | بیمه‌گر/درخواست خسارت | IN PROGRESS | NOT EVALUATED | ساخت، فهرست، جزئیات و ویرایش پیش‌نویس با Migration، ETag و ممیزی. ارجاع و پاسخ بیمه‌گر باز |
| P0-06 | مالی/خاتمه | NOT EVALUATED | NOT EVALUATED | گیت‌های Q-016/017/024/051؛ اثر وابسته بسته |
| P0-07 | تحویل مشترک | IN PROGRESS | NOT EVALUATED | `work/v1-backend-completion`، Locked Restore، Release Build و Publish موفق. ۶۰۸ PASS، صفر FAIL، ۲۸۸ SKIP. SQL/E2E احرازشده باز |
| P1-01 | پنل مرکزی/سازمان/اشتراک | NOT EVALUATED | NOT EVALUATED | حدود تفویض و روابط |
| P1-02 | ورود شخصی/نمایندگی/تحویل بیمه‌گر | IN PROGRESS | NOT EVALUATED | ورود شخصی `API_READY` و SQL در انتظار مالک. پیوند پرونده، نمایندگی و تحویل بیمه‌گر بازند. |
| P1-03 | گردش‌های تکمیلی | NOT EVALUATED | NOT EVALUATED | نسخه‌ها و استثناها |
| P1-04 | اعلان/برند/داشبورد/گزارش | IN PROGRESS | NOT EVALUATED | پردازش دوره‌ای Outbox با انتخاب Host و ناشر پیکربندی‌شده. Excel/PDF و providerهای عملیاتی باز |
| P1-05 | آمادگی عملیاتی | NOT EVALUATED | NOT EVALUATED | M7، SQL2019، Restore، خدمات و گیت بیرونی |

## پذیرش تحویل اولیه
- [ ] Commit/SHA مشترک، Release Build و Publish ثبت شد.
- [ ] مسیرهای تکمیل‌شده با Host/API واقعی و داده ساختگی اجرا شدند؛ خطای مانع و Skip جدا ثبت شد.
- [ ] تست Tenant منفی، نشست/CSRF، فایل خصوصی، اعتبارسنجی، رقابت ارزیابی و اثر مالی به نسبت قابلیت فعال انجام شد یا قسمت وابسته غیرفعال است.
- [ ] هیچ راز، داده مشتری، provider آزمایشی فعال در Production، یا عملیات مالی احرازنشده وجود ندارد.
- [ ] فهرست کارهای ناتمام، مسئول، مانع، گیت و اقدام بعدی در PROGRESS ثبت شد.
- [ ] مالک نسخه اولیه را با SHA و حدود تحویل تأیید کرد؛ وضعیت Production جداست.
