# وضعیت جاری InsuranceClaims

InsuranceClaims سامانه چندمستأجری کارگزاری‌ها برای پیگیری خسارت، ارزیابی، درخواست و ثبت پرداخت بیرونی است. [نمای محصول](docs/01-PRODUCT_OVERVIEW.md)

| موضوع | وضعیت در ۲۰۲۶-۱۱-۲۶ |
| --- | --- |
| مرحله | Phase 01 و Phase 02 تکمیل و با ADR-068 و ADR-102 رسماً بسته شدند. Phase 03 — Database Design & ERD با وزن ۱۰٪، در ۲۰۲۶-۱۱-۲۶ به وقت تهران در محدوده TASK-021 با ADR-106 آغاز شد. تحویل TASK-021 با AC-T021-01 برابر PARTIAL و ۱۱ PASS از ۱۲ در ADR-107 پذیرفته شد. DP-01 گزینه B طبق ADR-108 مصوب است. |
| خط مبنا | Requirements Baseline V1.0 مصوب در ADR-068 از نسخه `V1.0-Candidate-R02.1`. Software Architecture Baseline V1.0 از نسخه `V1.0-Candidate` در ADR-100 تصویب شد. هر دو وضعیت Approved دارند. |
| فناوری | Next.js، ASP.NET Core روی .NET 10، EF Core 10، پایگاه رابطه‌ای، Modular Monolith، Vertical Slice، Multi-Tenant، REST و OpenAPI. انتخاب موتور و کتابخانه‌های تکمیلی در مراحل مقصد. |
| تصمیم‌های حساس | Mobile Number + OTP، تأیید رابطه با Operator یا Broker، پذیرش ریسک Q-065، دسترسی کامل Super Admin و شرط حقوقی Q-057، اختیار مالی سازمان ثبت‌کننده، گزارش بدون اثر مالی و منع خاتمه نامعتبر. |
| موانع و شروط | صفر مانع محتوایی خط مبنا، صفر مانع کل معماری و صفر ماژول مسدود برای طراحی مفهومی. ۳۲ وابستگی پیاده‌سازی، ۹ تعویق و ۱۱ اثر بیرونی یا انتشار با هم‌پوشانی. |
| پیشرفت رسمی | Phase 01 برابر ۱۰۰٪ با وزن ۸٪. Phase 02 برابر ۱۰۰٪ با وزن ۷٪ و پنج فعالیت از پنج. Phase 03 تا 10 هرکدام ۰٪. کل پروژه ۱۵٪ و چک‌لیست ۱۰ از ۵۰. |
| Phase 02 | TASK-016 تا TASK-020 و TASK-018-R01 پذیرفته‌اند. AP-01 تا AP-11 مصوب‌اند و AP-04 شامل AP-04A/B است. هر پنج فعالیت احراز شدند. |
| MFA | گذرواژه و SMS OTP در جریان‌های مشمول MFA و CAPTCHA به‌عنوان کنترل ضدخودکارسازی طبق ADR-087. ورود عادی با شماره موبایل و OTP است. آثار امنیتی و شواهد بیرونی در مدل تهدید پیگیری می‌شوند. |
| TASK-019 | تحویل و محدودیت‌ها در ADR-094 پذیرفته شدند. AP-06 تا AP-11 در ADR-095 مصوب و شرط ۲۵ واحد گروه چهارم در ADR-096 احراز شد. سابقه توقف و تخطی Sandbox در ADR-085 محفوظ است. |
| TASK-020 | تحویل با ۱۲ معیار PASS مستنداتی و حفظ حدود وارسی در ADR-098 پذیرفته شد. ۱۰ واحد فعالیت پایانی در ADR-101 ثبت شد. |
| Review مستقل | مالک محصول بازبینی مستقل Phase 02 و TASK-021 را به‌ترتیب در ADR-099 و ADR-113 رد کرد. TASK-015-R03 لغوشده است. |
| Checkpoint و Git | مالک محصول GIT-CHECKPOINT-01 را پذیرفت و Private بودن مخزن و Push تکمیلی را تایید کرد. SHA تاریخی `6b761d35ba080e1645aa1681846b8303d2d1542b` در ADR-105 است. HEAD و مرجع محلی `origin/main` روی Commit پنج‌فایلی `840f88a4a719d2be5e81096041021fb997ee927e` هستند. وضعیت GitHub به گزارش مالک محصول متکی است. |
| محیط و مجوز | Codex در Workspace Sandbox پیش‌فرض کار می‌کند. محدودیت نوشتن Git و شکست تاریخی `.git/index.lock` در سابقه برقرارند. Commit و Push این تحویل پس از وارسی فهرست و رازها طبق ADR-114 دستی توسط مالک محصول مجازند. مجوز مشروط TASK-022 در ADR-115 ثبت شده است. پیش‌نیازهای ثبت و طراحی احراز شده‌اند و شروع اجرا در انتظار دستور جداگانه و خودبسنده است. شروط Q-050/055/057/065/066 و سایر شروط بهره‌برداری برقرارند. |

[تحویل نشست](HANDOFF.md) · [خط مبنای رسمی](docs/14-REQUIREMENTS_BASELINE.md) · [گزارش خاتمه](docs/tasks/PHASE-01-CLOSURE.md) · [ممیزی سؤال‌ها](docs/10-OPEN_QUESTIONS.md) · [مبانی معماری](docs/15-ARCHITECTURE_FOUNDATION.md) · [تحویل TASK-016](docs/tasks/TASK-016-COMPLETION.md) · [معماری ماژول‌ها](docs/16-MODULE_ARCHITECTURE.md) · [تحویل TASK-017](docs/tasks/TASK-017-COMPLETION.md)

[معماری Tenant، هویت و امنیت](docs/17-TENANT_IDENTITY_SECURITY_ARCHITECTURE.md) · [مدل تهدید و سناریوها](docs/18-SECURITY_THREAT_MODEL.md) · [تحویل TASK-018](docs/tasks/TASK-018-COMPLETION.md)

[ارزیابی نشست](docs/19-SESSION_ARCHITECTURE_EVALUATION.md) · [گزارش TASK-018-R01](docs/tasks/TASK-018-R01-COMPLETION.md)

[احراز گروه سوم](docs/tasks/PHASE-02-EXECUTION_PLAN.md#احراز-گروه-سوم) · [مصوبات جاری](docs/11-DECISIONS.md#adr-081--پذیرش-task-018-r01) · [سابقه TASK-019](PROGRESS.md#task-019--توقف-تاریخی-و-ثبت-ازسرگیری)

[سازگاری و قابلیت اتکا](docs/20-CONSISTENCY_INTEGRATION_RELIABILITY.md) · [API و ممیزی](docs/21-API_AUDIT_ARCHITECTURE.md) · [تحویل TASK-019](docs/tasks/TASK-019-COMPLETION.md)

[خط مبنای معماری مصوب](docs/22-ARCHITECTURE_BASELINE.md) · [ورودی Phase 03 و Phase 04](docs/23-PHASE-03-DATABASE_DESIGN_INPUTS.md) · [گزارش TASK-020](docs/tasks/TASK-020-COMPLETION.md) · [خاتمه رسمی Phase 02](docs/tasks/PHASE-02-CLOSURE.md)

[مجوز شروع Phase 03](docs/11-DECISIONS.md#adr-106--مجوز-شروع-phase-03-و-task-021) · [ADR-107](docs/11-DECISIONS.md#adr-107--پذیرش-تحویل-task-021-با-محدودیت) · [مدل داخلی Phase 03](docs/tasks/PHASE-03-EXECUTION_PLAN.md) · [شواهد تاریخی تحویل](docs/tasks/TASK-021-COMPLETION.md) · [ADR-115](docs/11-DECISIONS.md#adr-115--مجوز-مشروط-task-022)
