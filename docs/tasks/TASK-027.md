# TASK-027 · Microsoft SQL Server، EF Core Provider و فناوری ماندگاری

**وضعیت جاری · ACCEPTED.** D1 در ADR-193 پذیرش تحویل مستنداتی را ثبت کرد. وضعیت جدول و گزارش زیر نمای زمان تحویل است. تصمیم‌های موتور، نسخه و Edition و وضعیت ردیف ۱ طبق ADR-194 تا ADR-196 و ارزیابی TASK-028 خوانده شوند. [پذیرش](../11-DECISIONS.md#adr-193--پذیرش-task-027) · [شاهد و حد پذیرش فعالیت](TASK-028-BACKEND-AUTHENTICATION-DECISION-PACKAGE.md#شاهد-sql-server-و-وضعیت-فعالیت-داده)

| مشخصه | وضعیت |
| --- | --- |
| اجرا | **DELIVERED / AWAITING ARCHITECT REVIEW** · تحویل مستنداتی |
| مجوز | بند ۱ ابلاغ «InsuranceClaims — TASK-027 \| Microsoft SQL Server, EF Core Provider & Persistence Technology» در گفتگوی پروژه. [ADR-192](../11-DECISIONS.md#adr-192--مجوز-مستنداتی-task-027) |
| ورودی تصمیم مالک | موتور Microsoft SQL Server در ADR-191 مصوب است. TASK-026 پذیرفته، مدل داخلی و توالی مصوب و چهار انتخاب قبلی در ADR-188 تا ADR-190 ثبت شده‌اند. نسخه، Provider، Edition، استقرار و مجوز بازند. |
| مبنای فنی | Database Baseline V1.0، ۷۹ نامزد و ۱۲ نمای ERD در طراحی منطقی کل MVP. .NET 10، EF Core 10 و Blazor Web App / Interactive WebAssembly با Host و Client هم‌مبدأ طبق معماری مصوب. [خط مبنای داده](../29-DATABASE_BASELINE.md) · [اصلاحیه معماری](../22-ARCHITECTURE_BASELINE_AMENDMENT_V1.1.md#مدل-b-مصوب-در-fe-01-و-fe-02) |

## دامنه و معیار مصوب

ردیف ۱ برنامه مصوب Phase 04 مبنای ارزیابی است. بسته باید سازگاری موتور و Provider و نسخه/Edition، توان اعمال قیود و رقابت، پشتیبانی، Migration و Restore، هزینه مجوز جدا از TCO و شرایط جایگزینی را مستند کند. ماتریس، مدل منطقی و بسته قابلیت را به محدودیت گزینه و شاهد و محیط آزمون مقصد می‌برد. مجوز این نوبت تهیه بسته و وارسی ایستا در Workspace Sandbox است. رأی مالک برای انتخاب‌های باز و پذیرش مستقل کل فعالیت پس از احراز شاهد لازم است. [معیار برنامه](PHASE-04-EXECUTION_PLAN.md#پنج-فعالیت-رسمی-و-وزن-داخلی-مصوب) · [سیاست گیت‌ها](TASK-025-TRACEABILITY.md#رجیستری-گیتهای-الزامآور-adr-181)

**تحویل.** یک بسته چهاررأیی برای نسخه مبنا، Provider، Edition غیرتولیدی و Production، ماتریس قابلیت و قیود، هزینه و کسری شاهد و گزارش وارسی. تکمیل تحویل مستنداتی با تصویب پیشنهادها، اجرای آزمون، پذیرش فعالیت و مجوز Task بعدی وضعیت جداگانه دارد. [بسته پیشنهادی](TASK-027-SQLSERVER-TECHNOLOGY-DECISION-PACKAGE.md) · [گزارش تحویل](TASK-027-COMPLETION.md)
