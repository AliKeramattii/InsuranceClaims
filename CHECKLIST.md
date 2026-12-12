# CHECKLIST — تحویل اولیه
وضعیت شروع بر اساس شواهد ارسالی، نه بررسی زنده؛ این چک‌لیست درصد وزنی تاریخی را جایگزین محاسبات گذشته نمی‌کند. علی پس از ادغام آن را به‌روز کند.

وضعیت‌ها: `TODO`، `IN PROGRESS`، `CONTRACT_READY`، `API_READY`، `UI_READY`، `INTEGRATED`، `VERIFIED`، `BLOCKED`، `NOT EVALUATED`، `DEFERRED FOR DELIVERY`. وضعیت هر ستون مستقل است؛ VERIFIED فقط بر اساس شاهد. P0 اولویت؛ P1 دامنه کامل V1 و بدهی تحویل اولیه.

| ID | قابلیت | Backend (عاطفه) | Frontend (علی) | شاهد/مانع/اقدام |
|---|---|---|---|---|
| P0-01 | ورود، عضویت، برند و اعضا | بخشی آماده؛ API اعضا طبق ZIP | IN PROGRESS | 438 PASS؛ SQL 240 Skip؛ UI/Track B احراز ادغام نشده |
| P0-02 | ثبت، طرفین، خودرو، بیمه، فایل | IN PROGRESS | IN PROGRESS | ثبت/پیوست موجود؛ سقف دو خودرو و اطلاعات تکمیلی بررسی |
| P0-03 | بررسی، مدرک، تکراری | NOT EVALUATED | NOT EVALUATED | قواعد اپراتور و کارگزار |
| P0-04 | ارزیابی | NOT EVALUATED | NOT EVALUATED | عرضه، رقابت، گزارش |
| P0-05 | بیمه‌گر/درخواست خسارت | NOT EVALUATED | NOT EVALUATED | قرارداد و پنل مستقل |
| P0-06 | مالی/خاتمه | NOT EVALUATED | NOT EVALUATED | گیت‌های Q-016/017/024/051؛ اثر وابسته بسته |
| P0-07 | تحویل مشترک | NOT EVALUATED | NOT EVALUATED | Build/SQL/E2E/Publish، SHA نهایی |
| P1-01 | پنل مرکزی/سازمان/اشتراک | NOT EVALUATED | NOT EVALUATED | حدود تفویض و روابط |
| P1-02 | ورود شخصی/نمایندگی/تحویل بیمه‌گر | NOT EVALUATED | NOT EVALUATED | حریم خصوصی و رابطه جاری |
| P1-03 | گردش‌های تکمیلی | NOT EVALUATED | NOT EVALUATED | نسخه‌ها و استثناها |
| P1-04 | اعلان/برند/داشبورد/گزارش | NOT EVALUATED | NOT EVALUATED | Excel/PDF و provider |
| P1-05 | آمادگی عملیاتی | NOT EVALUATED | NOT EVALUATED | M7، SQL2019، Restore، خدمات و گیت بیرونی |

## پذیرش تحویل اولیه
- [ ] Commit/SHA مشترک، Release Build و Publish ثبت شد.
- [ ] مسیرهای تکمیل‌شده با Host/API واقعی و داده ساختگی اجرا شدند؛ خطای مانع و Skip جدا ثبت شد.
- [ ] تست Tenant منفی، نشست/CSRF، فایل خصوصی، اعتبارسنجی، رقابت ارزیابی و اثر مالی به نسبت قابلیت فعال انجام شد یا قسمت وابسته غیرفعال است.
- [ ] هیچ راز، داده مشتری، provider آزمایشی فعال در Production، یا عملیات مالی احرازنشده وجود ندارد.
- [ ] فهرست کارهای ناتمام، مسئول، مانع، گیت و اقدام بعدی در PROGRESS ثبت شد.
- [ ] مالک نسخه اولیه را با SHA و حدود تحویل تأیید کرد؛ وضعیت Production جداست.
