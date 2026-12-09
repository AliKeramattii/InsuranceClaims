# InsuranceClaims | خسارت بیمه

این محصول به کارگزاری‌های بیمه کمک می‌کند پرونده خسارت را از ثبت اولیه تصادف تا ارزیابی، ارجاع درخواست به بیمه‌گر، ثبت پرداخت‌های انجام‌شده و بستن پرونده پیگیری کنند. هر کارگزاری محیط، کاربران، ارزیاب‌ها، تنظیمات و پرونده‌های خودش را دارد. نسخه مشترک نرم‌افزار با ظاهر قابل تنظیم برای هر کارگزاری عرضه می‌شود.

## وضعیت پروژه

Phase 01 تا Phase 05 بسته شده‌اند (پیشرفت رسمی ۳۰٫۰۰٪). توسعه Backend و Frontend برای تحویل MVP تا ۲۰۲۶-۱۲-۱۳ در جریان است. [خلاصه محصول](PRD.md) · [نقشه راه و برنامه MVP](PLAN.md#برنامه-تحویل-mvp-تا-۲۰۲۶-۱۲-۱۳) · [وضعیت جاری](CONTEXT.md)

پشته: .NET 10، ASP.NET Core Modular Monolith با Vertical Slice، EF Core 10 روی SQL Server، REST/OpenAPI و Blazor Web App با Interactive WebAssembly هم‌مبدأ. [راه‌اندازی محلی](docs/PROJECT_SETUP.md)

## ساختار Workspace

| مسیر | کاربرد |
| --- | --- |
| [AGENTS.md](AGENTS.md) | دستورهای دائمی همکاری، امنیت، مستندسازی و تحویل |
| [CONTEXT.md](CONTEXT.md) و [HANDOFF.md](HANDOFF.md) | وضعیت جاری پروژه و تحویل آخرین نشست |
| [PLAN.md](PLAN.md) | ترتیب مراحل، وابستگی‌ها، معیارها و وزن مصوب پیشرفت |
| [PROGRESS.md](PROGRESS.md) | گزارش‌های تاریخ‌دار Taskها و شواهد محاسبه پیشرفت |
| [docs/](docs/) | مستندات محصول، نیازمندی‌ها و تصمیم‌ها |
| [docs/AGENT_WORKFLOW.md](docs/AGENT_WORKFLOW.md) | گردش همکاری، اجرای Task و بازبینی مستقل |
| [docs/tasks/](docs/tasks/) و [docs/reviews/](docs/reviews/) | شرح کارها و گزارش‌های بازبینی مستقل |
| [PRD.md](PRD.md) | خلاصه نیازمندی‌های محصول |
| [src/Web/](src/Web/) | Host (API و میزبان Blazor) و Client (Blazor WebAssembly) |
| [tests/](tests/) | آزمون‌های xUnit v3 |

## مسیر مطالعه

1. برای شناخت محصول، [نمای کلی](docs/01-PRODUCT_OVERVIEW.md)، [نیازمندی‌های عملکردی](docs/02-REQUIREMENTS.md)، [قوانین کسب‌وکار](docs/03-BUSINESS_RULES.md) و [نقش‌ها و مجوزها](docs/04-ROLES_PERMISSIONS.md) را بخوانید.
2. برای بررسی فرایندها، [گردش کارها](docs/05-WORKFLOWS.md)، [وضعیت‌ها](docs/06-STATE_MACHINES.md) و [سناریوهای کاربرد](docs/07-USE_CASES.md) را ببینید.
3. برای بررسی کیفیت و تحویل، [نیازمندی‌های غیرعملکردی](docs/08-NON_FUNCTIONAL_REQUIREMENTS.md)، [معیارهای پذیرش](docs/09-ACCEPTANCE_CRITERIA.md) و [نیازمندی‌های شخصی‌سازی](docs/12-BRANDING_REQUIREMENTS.md) را بررسی کنید.
4. برای مشاهده نسخه مصوب و شروط قابلیت‌های وابسته، [خط مبنای رسمی](docs/14-REQUIREMENTS_BASELINE.md)، [ممیزی سؤال‌ها](docs/10-OPEN_QUESTIONS.md) و [دفتر تصمیم‌ها](docs/11-DECISIONS.md) را ببینید.

ساختار، گردش کار و نام وضعیت‌هایی که برچسب «پیشنهادی» دارند برای بررسی تهیه شده‌اند. وضعیت «نیازمند تأیید» یعنی اجرای بخش وابسته به پاسخ توسعه‌دهنده است. قاعده یا نیاز قطعی از شرح تأییدشده پروژه ثبت شده است.
