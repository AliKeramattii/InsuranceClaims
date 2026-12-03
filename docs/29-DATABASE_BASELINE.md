# Database Baseline V1.0

| فیلد | مقدار |
| --- | --- |
| Baseline Name | Database Baseline V1.0 |
| Source Version | `29-DATABASE_BASELINE-CANDIDATE-FINAL.md` |
| Approved Version | `V1.0` |
| Status | Approved / Effective |
| Approval Authority | Product Owner |
| Approval Method | Explicit Product Owner Confirmation · ADR-185 |
| Approval Registration | 2026-12-04 00:35:25.370 +03:30 · Asia/Tehran |
| Scope | طراحی منطقی پایگاه داده · ۷۹ نامزد جدول · دامنه کامل MVP |
| Candidate Identity | 5982 بایت · SHA-256 `99A3B22AB23C37371B394D619E948A6940EA96202D5BEBA28FCAD1BD27E41E1C` |

جدول اجزا، هویت نسخه‌های بررسی‌شده هنگام رأی را ثبت می‌کند. وضعیت رسمی در PLAN و برنامه Phase 03 پس از ثبت خاتمه همگام می‌شود. [ADR-185](11-DECISIONS.md#adr-185--تصویب-database-baseline-v10) · [نامزد مصوب](29-DATABASE_BASELINE-CANDIDATE-FINAL.md) · [خاتمه رسمی Phase 03](tasks/PHASE-03-CLOSURE.md)

## اجزای نسخه مورد رأی

| مرجع و جزء | بایت | SHA-256 خام |
| --- | ---: | --- |
| [Requirements Baseline V1.0](14-REQUIREMENTS_BASELINE.md) | 10704 | `92B600FB0133D44423DCD74BBE29BE9B149F1958D587FDEE814B204F3E663CC7` |
| [Architecture Baseline V1.0](22-ARCHITECTURE_BASELINE.md) | 73835 | `95DBFA9031A7039ABFF8528395B9D39E86A3640D52504C0B2C3A330660CCE0D6` |
| [اصلاحیه مؤثر معماری V1.1](22-ARCHITECTURE_BASELINE_AMENDMENT_V1.1.md) | 43227 | `37C540017C8E27C14B4E915E0D3E7D5265868D210F7E79EBEA68980B468472E8` |
| [مدل CLM و قرارداد K24-04](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | 78853 | `C18A321FBDDC5D5BA7B923CD55B94A8BE056EAA8D113805C034F737DD77D1881` |
| [مدل تلفیقی، موجودی و ERD](28-INTEGRATED_DATABASE_DATA_MODEL.md) | 90935 | `94D539811A3CD6EF826A2ECEF31A87944D029FC570F36E8B8FC28C66043DC462` |
| [فرهنگ داده](tasks/TASK-025-DATA_DICTIONARY.md) | 251485 | `E7E7AB58097D1F2C392379FE9C95F9D26E190AA510A512D6FC5DF2C3A0EF9F4E` |
| [ردیابی، احراز فنی و گیت‌ها](tasks/TASK-025-TRACEABILITY.md) | 157732 | `5AC71034511D6B10257C733FF952DB7AD68A3646BC9E75FBC7B465DCD31A389B` |
| [معیار Phase 03 در PLAN](../PLAN.md) | 47050 | `799559EDD7A703AA12C133BF45F47393114005098E8A1C855217B0FB0EB74CF4` |
| [برنامه اجرایی و معیار TASK-025](tasks/PHASE-03-EXECUTION_PLAN.md) | 41859 | `0917B092A7DAF7E93DB08ECE364DF96BB7C4CC3E9F3B677EB30F1C2E23120D63` |

مدل تلفیقی و فرهنگ، ۷۹ نامزد و ۱۲ نمای ERD جاری را نگه می‌دارند. هویت و روابط مصوب، از جمله استقلال D03 و D07، برقرارند. مدل ۲۷ قید منطقی K24-04 را برای یکتایی اثر تجاری بر مراجع موجود صریح می‌کند. Requirements Baseline V1.0 و Architecture Baseline V1.1 در محدوده جانشینی مصوب نافذند. حدود پذیرش تاریخی تحویل‌های TASK-021 تا TASK-024 محفوظ‌اند. [نامزد پیشین و شمارش مستند](29-DATABASE_BASELINE-CANDIDATE-R02.md#مدل-منطقی-تثبیتشده) · [تحویل TASK-025](tasks/TASK-025.md)

## اعتبار و الزامات استفاده

- مبنای منطقی ثبت نسخه‌ها، تعلق، اختیار، سابقه مالی، محاسبه مانده معتبر، جلوگیری از تکرار اثر، مغایرت و خاتمه در تمام دامنه MVP است. رفتار بسته و قیود Tenant، حق جاری، Guard، Audit، Idempotency، Restore، مالکیت و نگهداری در دامنه این قراردادند.
- در Q-016/017/024/051 تأیید قاعده تجاری و کفایت مدل مستند شده‌اند. شاهد تخصصی و عملیاتی هر چهار سؤال باز است. شاهد لازم قبل از تصمیم پیاده‌سازی وابسته و پیش از فعال‌سازی واقعی طبق رجیستری احراز می‌شود. در فقدان شاهد، مسیر اثر و خاتمه وابسته بسته می‌ماند. گیت‌های حقوقی، امنیتی، فیزیکی و M7 نیز در موعد مقرر الزام‌آورند. این رأی اعتبار عملیاتی یا مجوز انتشار اعطا نمی‌کند. [رجیستری گیت‌ها](tasks/TASK-025-TRACEABILITY.md#رجیستری-گیتهای-الزامآور-adr-181)
- اگر شواهد مقصد ناسازگاری در اختیار، تعلق، تمایز هویت پرداخت یا قرارداد effect/Restore نشان دهند، تصمیم پیاده‌سازی و فعال‌سازی همان عملیات متوقف می‌شوند. تغییر معنایی یا ساختاری پس از ثبت اثر و احراز دوباره بند وابسته، تنها با رأی مستقل و نسخه افزایشی اعمال می‌شود. [کنترل تغییر](AGENT_WORKFLOW.md#تصمیم-پیش-از-اجرا)

## بسته قابلیت Phase 04

بسته نه‌ردیفی موجود برای موتور/Provider، رقابت و اثر دقیق، Guard/Isolation، ابطال، Index/صف، Restore و فایل خصوصی، OpenAPI، RTL و انتشار و بار مصرف می‌شود. ورودی تکمیلی این نسخه، توان اعمال ترتیب مشترک K24-04 بدون افشای Tenant، حفظ K24-05 و IP-04، و بازیابی شاهد تطبیق در K24-07 و OP-17 است. معمار و مسئول فنی در Phase 04 تحت مجوز جداگانه توان و هزینه اعمال این قیود و بازیابی را می‌سنجند. ضابطه تخصصی Q-024 پیش از تصمیم وابسته لازم است. ADR-174 و ۴۷ مدخل موجود برای ارزیابی آن فاز مرجع مقدماتی محفوظ‌اند. هیچ انتخاب فناوری از این بسته حاصل نمی‌شود. [بسته قابلیت](29-DATABASE_BASELINE-CANDIDATE-R01.md#بسته-قابلیت-phase-04-و-مراحل-مقصد) · [مطالعه و ۴۷ مدخل](tasks/PHASE-04-PRELIMINARY-TECHNOLOGY-STUDY.md)

شرط تصویب، ثبت رأی پذیرش هر دو فعالیت ۳ و ۴ و TASK-025 و سپس رأی صریح مستقل درباره همین نسخه است. خاتمه Phase 03 و شروع Phase 04 تصمیم‌های جداگانه‌اند.
