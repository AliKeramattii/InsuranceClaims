# InsuranceClaims | خسارت بیمه

این محصول به کارگزاری‌های بیمه کمک می‌کند پرونده خسارت را از ثبت اولیه تصادف تا ارزیابی، ارجاع درخواست به بیمه‌گر، ثبت پرداخت‌های انجام‌شده و بستن پرونده پیگیری کنند. هر کارگزاری محیط، کاربران، ارزیاب‌ها، تنظیمات و پرونده‌های خودش را دارد. نسخه مشترک نرم‌افزار با ظاهر قابل تنظیم برای هر کارگزاری عرضه می‌شود.

## وضعیت پروژه

Phase 01 تا Phase 05 (نیازمندی‌ها، معماری، طراحی پایگاه داده، انتخاب فناوری و راه‌اندازی پروژه) بسته‌اند و Phase 06 (زیرساخت Backend) با موارد باز پذیرفته شده است ([ADR-255](docs/11-DECISIONS.md#adr-255--پذیرش-مشروط-phase-06)). پیشرفت رسمی کل پروژه ۴۲٪ است. Backend شامل جداسازی Tenant، ورود کارمند و نشست، مجوز نقش و منبع، پیش‌نویس پرونده، Audit و پیوست خصوصی فایل است. رابط کاربری محصول هنوز ساخته نشده و ارائه‌دهنده واقعی پیامک، CAPTCHA، ذخیره‌سازی و آنتی‌ویروس وجود ندارد؛ نرم‌افزار آماده استقرار عملیاتی نیست. [وضعیت جاری](CONTEXT.md) · [شرح کار Phase 06](docs/tasks/TASK-032.md) · [موارد باز](docs/tasks/TASK-032.md#ریسکهای-باز-پذیرش-phase-06) · [نقشه راه](PLAN.md) · [خط مبنای نیازمندی‌ها](docs/14-REQUIREMENTS_BASELINE.md)

Frontend بر پایه Blazor WebAssembly روی .NET 10 و مدل B توسعه می‌یابد. Blazor Web App از میزبان ASP.NET Core و پروژه Client با Interactive WebAssembly، ورودی هم‌مبدأ و انتشار هماهنگ استفاده می‌کند. Backend یک Modular Monolith چندمستأجری با Vertical Slice است. REST API با OpenAPI مستند می‌شود و EF Core 10 داده را در پایگاه رابطه‌ای Shared Database / Shared Schema مدیریت می‌کند. موتور پایگاه داده Microsoft SQL Server است ([ADR-191](docs/11-DECISIONS.md#adr-191--انتخاب-موتور-microsoft-sql-server)) و سایر ابزارها طبق [خط مبنای فناوری](docs/30-TECHNOLOGY_BASELINE.md) انتخاب شده‌اند. [اصلاحیه مؤثر V1.1](docs/22-ARCHITECTURE_BASELINE_AMENDMENT_V1.1.md) · [وضعیت جاری پروژه](CONTEXT.md)

انتخاب‌های پایه و حدود آن‌ها در `ADR-001` تا `ADR-005` ثبت شده‌اند. مرجع جاری Frontend در بندهای معین ماتریس از V1.1 و ADR-147/148 خوانده می‌شود. [دفتر تصمیم‌ها](docs/11-DECISIONS.md)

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
| [src/Web/](src/Web/) | Host ‏ASP.NET Core ‏(API) و Client ‏Blazor WebAssembly |
| [src/Modules/](src/Modules/) | ده ماژول Backend |
| [src/Shared/](src/Shared/) | کد مشترک Persistence |
| [tests/](tests/) | تست‌های معماری، Setup و Integration |
| [scripts/](scripts/) | آماده‌سازی SQL محلی و اجرای تست‌های SQL |

## مسیر مطالعه

1. برای شناخت محصول، [نمای کلی](docs/01-PRODUCT_OVERVIEW.md)، [نیازمندی‌های عملکردی](docs/02-REQUIREMENTS.md)، [قوانین کسب‌وکار](docs/03-BUSINESS_RULES.md) و [نقش‌ها و مجوزها](docs/04-ROLES_PERMISSIONS.md) را بخوانید.
2. برای بررسی فرایندها، [گردش کارها](docs/05-WORKFLOWS.md)، [وضعیت‌ها](docs/06-STATE_MACHINES.md) و [سناریوهای کاربرد](docs/07-USE_CASES.md) را ببینید.
3. برای بررسی کیفیت و تحویل، [نیازمندی‌های غیرعملکردی](docs/08-NON_FUNCTIONAL_REQUIREMENTS.md)، [معیارهای پذیرش](docs/09-ACCEPTANCE_CRITERIA.md) و [نیازمندی‌های شخصی‌سازی](docs/12-BRANDING_REQUIREMENTS.md) را بررسی کنید.
4. برای مشاهده نسخه مصوب و شروط قابلیت‌های وابسته، [خط مبنای رسمی](docs/14-REQUIREMENTS_BASELINE.md)، [ممیزی سؤال‌ها](docs/10-OPEN_QUESTIONS.md) و [دفتر تصمیم‌ها](docs/11-DECISIONS.md) را ببینید.

ساختار، گردش کار و نام وضعیت‌هایی که برچسب «پیشنهادی» دارند برای بررسی تهیه شده‌اند. وضعیت «نیازمند تأیید» یعنی اجرای بخش وابسته به پاسخ توسعه‌دهنده است. قاعده یا نیاز قطعی از شرح تأییدشده پروژه ثبت شده است.
