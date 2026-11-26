# تحویل آخرین نشست InsuranceClaims

| موضوع | وضعیت در ۲۰۲۶-۱۱-۲۶ |
| --- | --- |
| خط مبنا و فاز | Phase 01 و 02 Completed and Closed هستند. Requirements Baseline V1.0 در ADR-068 و Software Architecture Baseline V1.0 در ADR-100 با وضعیت Approved ثبت شدند. خاتمه Phase 02 در ADR-102 و شروع Phase 03 برای TASK-021 در ADR-106 ثبت شد. |
| پذیرش قبلی | TASK-016 طبق ADR-070 پذیرفته شد. AP-01 و مجوز TASK-017 در ADR-071 و ADR-072 ثبت شدند. AP-02 در سابقه ADR-073 تصویب و TASK-017 با ۱۰ از ۱۰ معیار و محدودیت‌های گزارش در ADR-074 پذیرفته شد. |
| پیشرفت رسمی | Phase 01 و Phase 02 هرکدام ۱۰۰٪. پنج فعالیت Phase 02 با وزن‌های ۱۵/۲۵/۲۵/۲۵/۱۰ پذیرفته‌اند. Phase 03 برابر ۰٪ و پروژه ۱۵٪ است. چک‌لیست ۱۰ از ۵۰ است. |
| TASK-018 و R01 | TASK-018 با ۱۲ معیار مستنداتی در ADR-076 و R01 با ۸ معیار و حدود وارسی در ADR-081 پذیرفته شدند. AP-04A/B در ADR-082 و ADR-083 ثبت و شرط پذیرش گروه سوم در ADR-079 با تطبیق شواهد احراز شد. |
| MFA و شروط | ADR-087 گذرواژه و SMS OTP و کنترل CAPTCHA را برای مسیر مشمول ثبت می‌کند. ۳۳ تهدید اصلی، دو تهدید مشروط Token و T018-36/37 حفظ شدند. ردیابی اثر TASK-019 و شواهد Phase 03/04/09 افزوده شد. Q-055، Q-057 و دامنه پذیرش Q-065 طبق مصوبات جاری‌اند. |
| Checkpoint و Git | GIT-CHECKPOINT-01 با SHA تاریخی `6b761d35ba080e1645aa1681846b8303d2d1542b` در ADR-105 است. HEAD و مرجع محلی `origin/main` در وارسی فقط‌خواندنی برابر `840f88a4a719d2be5e81096041021fb997ee927e` بودند. Private بودن و Push تکمیلی تأیید مالک محصول‌اند. |
| محیط و محدودیت | Workspace Sandbox پیش‌فرض و دسترسی Git فقط‌خواندنی. شکست تاریخی Stage برای `.git/index.lock` در ثبت ADR-104 و PROGRESS محفوظ است. خطای ACL و فراخوانی خارج از مجوز TASK-019 در ADR-085 محفوظ است. |
| تغییرات در انتظار ثبت | تحویل TASK-021 و ثبت حاکمیتی در همان ۱۱ مسیر Working Tree است. شش مسیر Modified و پنج مسیر Untracked هستند. فهرست مسیرها در گزارش تحویل آمده است. Commit و Push دستی پس از وارسی محدوده و رازها طبق ADR-114 در اختیار مالک محصول است. |
| TASK-019 | تحویل در ADR-094 پذیرفته و AP-06 تا AP-11 در ADR-095 مصوب شدند. معیارها و ۹ شناسه AC گروه چهارم با شاهد طرح احراز و وزن در ADR-096 ثبت شد. |
| TASK-020 و مصوبات | TASK-020 در ADR-098 با ۱۲ PASS مستنداتی و حدود وارسی پذیرفته شد. TASK-016 تا TASK-020 و TASK-018-R01 پذیرفته و AP-01 تا AP-11 از جمله AP-04A/B مصوب‌اند. ماتریس ۳۷ تهدید و دفتر ۶۶ سؤال و شروط مقصد برقرارند. |
| Review مستقل | مالک محصول Review مستقل Phase 02 را در ADR-099 و TASK-021 را در ADR-113 رد کرد. Review بعدی به مجوز صریح همان دامنه وابسته است. |
| TASK-021 | تحویل مستنداتی با ۱۱ PASS از ۱۲ و حفظ AC-T021-01 برابر PARTIAL پذیرفته شد. مدل وزنی گزینه B و اصول DP-02/03/05 مصوب‌اند. انتخاب الگوی DP-04 به TASK-023/024 واگذار شد. |
| اقدام بعدی | پیش‌نیازهای ثبت و طراحی TASK-022 طبق ADR-115 احراز شده‌اند. شروع اجرا با دستور اجرایی جداگانه و خودبسنده است. ترتیب پیشنهادی، Commit و Push دستی ثبت جاری پیش از TASK-022 است. |

گردش جاری و مسئولیت آماده‌سازی Task، ارزیابی گزارش، اجرا، پذیرش و عملیات دستی Git در سند مرجع ثبت است. [گردش کار عامل‌ها](docs/AGENT_WORKFLOW.md)

سابقه نشست TASK-018. در وارسی مجدد تحویل TASK-018 در ۲۰۲۶-۱۱-۲۶ به وقت تهران، مقصد و عنوان بخش ۱۲۲ پیوند محلی، سازگاری ماتریس و گراف بدون چرخه با ۲۳ یال، ۱۱ بازیگر، ۱۲ نتیجه PASS مستنداتی، ۱۴ سناریو و ۳۳ تهدید (۲۲ زیاد، ۱۱ متوسط) تطبیق یافتند. پنج نمودار Mermaid ایستا بررسی شدند. چک‌لیست ۶ از ۵۰ و مقادیر ۹٫۷۵٪ رسمی و ۱۲٫۵۵٪ مشروط دوباره محاسبه شدند.

[خط مبنا](docs/14-REQUIREMENTS_BASELINE.md) · [برنامه Phase 02](docs/tasks/PHASE-02-EXECUTION_PLAN.md) · [تصمیم‌ها](docs/11-DECISIONS.md) · [معماری Tenant و امنیت](docs/17-TENANT_IDENTITY_SECURITY_ARCHITECTURE.md) · [تهدیدها](docs/18-SECURITY_THREAT_MODEL.md) · [تحویل TASK-018](docs/tasks/TASK-018-COMPLETION.md)

[ارزیابی نشست](docs/19-SESSION_ARCHITECTURE_EVALUATION.md) · [گزارش TASK-018-R01](docs/tasks/TASK-018-R01-COMPLETION.md)

[احراز گروه سوم](docs/tasks/PHASE-02-EXECUTION_PLAN.md#احراز-گروه-سوم) · [سابقه و وضعیت TASK-019](PROGRESS.md#task-019--توقف-تاریخی-و-ثبت-ازسرگیری)

[گزارش تحویل TASK-019](docs/tasks/TASK-019-COMPLETION.md) · [پیشنهادهای تاریخی و مراحل مقصد](docs/tasks/TASK-019.md#پیشنهادهای-نیازمند-تصمیم-مالک-محصول)

[خط مبنای معماری مصوب](docs/22-ARCHITECTURE_BASELINE.md) · [ورودی Phase 03 و Phase 04](docs/23-PHASE-03-DATABASE_DESIGN_INPUTS.md) · [گزارش TASK-020](docs/tasks/TASK-020-COMPLETION.md) · [خاتمه رسمی Phase 02](docs/tasks/PHASE-02-CLOSURE.md)

[برنامه مصوب Phase 03](docs/tasks/PHASE-03-EXECUTION_PLAN.md) · [مدل مفهومی](docs/24-DATABASE_CONCEPTUAL_MODEL.md) · [گزارش تاریخی TASK-021](docs/tasks/TASK-021-COMPLETION.md) · [ADR-114](docs/11-DECISIONS.md#adr-114--مجوز-ثبت-دستی-git-برای-task-021) · [ADR-115](docs/11-DECISIONS.md#adr-115--مجوز-مشروط-task-022)
