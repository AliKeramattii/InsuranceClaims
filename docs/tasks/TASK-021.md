# TASK-021 — آغاز طراحی پایگاه داده و مدل مفهومی

| موضوع | ثبت |
| --- | --- |
| فاز و مجوز | Phase 03 — Database Design & ERD. بخش ۰ «Execution contract» پیوست مالک محصول، تاریخ ۲۰۲۶-۱۱-۲۶ به وقت تهران، پذیرش Checkpoint، تأیید Push تکمیلی و Private بودن و مجوز صریح شروع فاز و اجرای صرفاً TASK-021. [ADR-106](../11-DECISIONS.md#adr-106--مجوز-شروع-phase-03-و-task-021) |
| وضعیت تحویل | اجرا و پذیرش انسانی در گزارش تکمیل جداگانه ثبت می‌شوند. |
| محدوده کار | ورودی مصوب، طرح پنج گروه، موجودی مالکیت/دامنه، روابط و ERD اولیه، ردیابی قیدها و شواهد، پیشنهادها و تعویق‌ها، وارسی ایستا و ثبت آغاز فاز. |
| محدوده محیط | Workspace Sandbox پیش‌فرض، Git فقط‌خواندنی، فقط مستندات و نمونه ساختگی. اجرای SQL/EF، Migration، گزینش فناوری، Review مستقل و Task بعدی به مجوز و مرحله مربوط وابسته‌اند. |
| شناسه‌های آزاد در پیش‌وارسی | پس از ADR-105، TASK-020 و سند ۲۳، شناسه‌های ADR-106، TASK-021 و سند ۲۴ آزاد بودند. TASK-022 تا TASK-025 جایگاه‌های پیشنهادی برنامه‌اند. |

## منابع و وضعیت

| مرجع | نسخه و بخش مورد استفاده |
| --- | --- |
| [AGENTS.md](../../AGENTS.md) · [CONTEXT.md](../../CONTEXT.md) · [HANDOFF.md](../../HANDOFF.md) · [گردش کار](../AGENT_WORKFLOW.md) | محدوده Sandbox، شواهد پایان فاز و قواعد مجوز و ثبت دستی Git. |
| [PLAN.md](../../PLAN.md#۳-طراحی-پایگاه-داده-و-erd) · [PROGRESS.md](../../PROGRESS.md) · [CHECKLIST.md](../../CHECKLIST.md) · [تصمیم‌ها](../11-DECISIONS.md) | وزن رسمی Phase 03 و پنج ردیف، ADR-011/014/066، خاتمه‌ها و سابقه ADR-103 تا ADR-105. |
| [Requirements Baseline](../14-REQUIREMENTS_BASELINE.md) · [خاتمه Phase 01](PHASE-01-CLOSURE.md) | Approved V1.0 از V1.0-Candidate-R02.1، ADR-068. رفتار و حدود V1 و گیت‌ها. |
| [Software Architecture Baseline](../22-ARCHITECTURE_BASELINE.md) · [خاتمه Phase 02](PHASE-02-CLOSURE.md) | Approved V1.0 از V1.0-Candidate، ADR-100 و خاتمه ADR-102. AP-01 تا AP-11، AP-04A/B، ADR-087. |
| [بسته ورودی داده](../23-PHASE-03-DATABASE_DESIGN_INPUTS.md) | خروجی TASK-020 همراه Baseline مصوب. بخش‌های مالکیت، انتساب، یکپارچگی، تاریخچه و معیار Phase 04. عبارت انتظار مجوز در سند، وضعیت تاریخی زمان تحویل است. |
| [معماری ماژول](../16-MODULE_ARCHITECTURE.md#مالکیت-منطقی-داده) · [هویت و Tenant](../17-TENANT_IDENTITY_SECURITY_ARCHITECTURE.md) · [طرح نشست](../19-SESSION_ARCHITECTURE_EVALUATION.md) | موجودی مرجع AP-02، مرز AP-03/05، نتیجه مؤثر AP-04A/B و ADR-087. گزینه‌های تاریخی شماری از بندها با ADRهای مصوب تعیین تکلیف شده‌اند. |
| [تهدیدها](../18-SECURITY_THREAT_MODEL.md) · [دفتر سؤال‌ها](../10-OPEN_QUESTIONS.md#شواهد-معماری-task-020) | ۳۷ تهدید، ۶۶ سؤال و شروط مقصد. بخش‌های تاریخی و آخرین شواهد مؤثر به تفکیک. |
| [سازگاری و قابلیت اتکا](../20-CONSISTENCY_INTEGRATION_RELIABILITY.md) · [API و Audit](../21-API_AUDIT_ARCHITECTURE.md) | ماتریس‌های OP/IP/S و Audit با وضعیت مؤثر AP-06 تا AP-11 طبق ADR-095. |
| [FR](../02-REQUIREMENTS.md) · [BR](../03-BUSINESS_RULES.md) · [نقش‌ها](../04-ROLES_PERMISSIONS.md) · [گردش‌ها](../05-WORKFLOWS.md) · [گذارها](../06-STATE_MACHINES.md) · [UC](../07-USE_CASES.md) · [NFR](../08-NON_FUNCTIONAL_REQUIREMENTS.md) · [AC](../09-ACCEPTANCE_CRITERIA.md) | اسناد دامنه زیر خط مبنا، ثبت، پرونده، مدارک، ارزیابی، درخواست، مالی، خاتمه و قیود امنیتی. |
| [ماتریس داده](../13-PROPOSED_DATA_ACCESS.md) · [برندینگ](../12-BRANDING_REQUIREMENTS.md) | دسته و عملیات مصوب با ADR-060/067 و AP-05، Q-007 در سطح فیلد. چرخه نشر و دارایی برند با ADR-046/064 و AP-10. |

## خروجی‌ها و معیار تحویل

[برنامه Phase 03](PHASE-03-EXECUTION_PLAN.md) · [مدل مفهومی](../24-DATABASE_CONCEPTUAL_MODEL.md) · [پیوست ردیابی](TASK-021-TRACEABILITY.md) · [گزارش تکمیل](TASK-021-COMPLETION.md)

| شناسه | شرط مشاهده‌پذیر |
| --- | --- |
| AC-T021-01 | مجوز واقعی، پیش‌وارسی Git و Sandbox، حدود عملیات. |
| AC-T021-02 | ورودی معتبر، نسخه‌ها، پنج ردیف موجود و شناسه‌های آزاد. |
| AC-T021-03 | نگاشت گروه‌ها، دروازه پذیرش، وابستگی و وزن مشروط. |
| AC-T021-04 | تطبیق ۲۹ ردیف با مالک، نوع، شناسه و Task مقصد. |
| AC-T021-05 | ده ماژول و ۲۳ یال، دامنه و اختیار تغییر. |
| AC-T021-06 | ERD و روابط معنایی با هویت، چرخه، چندگانگی یا مرجع ابهام و وارسی منبع. |
| AC-T021-07 | ناورداهای دامنه تا REV-019 و خاتمه، نسخه، مبلغ و زمان. |
| AC-T021-08 | هویت، احراز مصوب، انتساب Tenant، بیمه‌گر و نمونه رد. |
| AC-T021-09 | الزام ماندگار ابطال، Audit، Outbox، Idempotency، فایل، نما و بازیابی و واگذاری Provider. |
| AC-T021-10 | پوشش سؤال و تهدید، گیت‌ها، گزینه و تصمیم‌های باز. |
| AC-T021-11 | وارسی ایستا و نگاشت OP/IP/S/Audit با شاهد آینده. |
| AC-T021-12 | هش و سابقه، پیشرفت رسمی و حدود تحویل. |

پس از ارائه گزارش، پذیرش Task، تصویب وزن و معیار فعالیت و مجوز Task بعدی جداگانه ثبت می‌شوند.
