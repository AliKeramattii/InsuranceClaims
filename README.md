# InsuranceClaims | خسارت بیمه

این محصول به کارگزاری‌های بیمه کمک می‌کند پرونده خسارت را از ثبت اولیه تصادف تا ارزیابی، ارجاع درخواست به بیمه‌گر، ثبت پرداخت‌های انجام‌شده و بستن پرونده پیگیری کنند. هر کارگزاری محیط، کاربران، ارزیاب‌ها، تنظیمات و پرونده‌های خودش را دارد. نسخه مشترک نرم‌افزار با ظاهر قابل تنظیم برای هر کارگزاری عرضه می‌شود.

## وضعیت پروژه

مهندسی نیازمندی‌ها رسماً تکمیل شد و مالک محصول Requirements Baseline V1.0 را تصویب کرد. پیشرفت رسمی Phase 01 برابر ۱۰۰٪ و کل پروژه ۸٪ است. Phase 02 آغاز نشده و منتظر مجوز صریح و جداگانه مالک محصول است. [خط مبنای رسمی](docs/14-REQUIREMENTS_BASELINE.md) · [گزارش خاتمه](docs/tasks/PHASE-01-CLOSURE.md) · [نقشه راه](PLAN.md)

Frontend بر پایه Blazor WebAssembly روی .NET 10 و مدل B توسعه می‌یابد. Blazor Web App از میزبان ASP.NET Core و پروژه Client با Interactive WebAssembly، ورودی هم‌مبدأ و انتشار هماهنگ استفاده می‌کند. Backend یک Modular Monolith چندمستأجری با Vertical Slice است. REST API با OpenAPI مستند می‌شود و EF Core 10 داده را در پایگاه رابطه‌ای Shared Database / Shared Schema مدیریت می‌کند. انتخاب موتور و ابزارهای تکمیلی در مراحل مقصد و با تأیید مالک محصول انجام می‌شود. [اصلاحیه مؤثر V1.1](docs/22-ARCHITECTURE_BASELINE_AMENDMENT_V1.1.md) · [وضعیت جاری پروژه](CONTEXT.md)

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
| [backend/](backend/) | محل توسعه Backend پس از تأیید مرحله راه‌اندازی |
| [frontend/](frontend/) | محل توسعه Frontend پس از تأیید مرحله راه‌اندازی |

## مسیر مطالعه

1. برای شناخت محصول، [نمای کلی](docs/01-PRODUCT_OVERVIEW.md)، [نیازمندی‌های عملکردی](docs/02-REQUIREMENTS.md)، [قوانین کسب‌وکار](docs/03-BUSINESS_RULES.md) و [نقش‌ها و مجوزها](docs/04-ROLES_PERMISSIONS.md) را بخوانید.
2. برای بررسی فرایندها، [گردش کارها](docs/05-WORKFLOWS.md)، [وضعیت‌ها](docs/06-STATE_MACHINES.md) و [سناریوهای کاربرد](docs/07-USE_CASES.md) را ببینید.
3. برای بررسی کیفیت و تحویل، [نیازمندی‌های غیرعملکردی](docs/08-NON_FUNCTIONAL_REQUIREMENTS.md)، [معیارهای پذیرش](docs/09-ACCEPTANCE_CRITERIA.md) و [نیازمندی‌های شخصی‌سازی](docs/12-BRANDING_REQUIREMENTS.md) را بررسی کنید.
4. برای مشاهده نسخه مصوب و شروط قابلیت‌های وابسته، [خط مبنای رسمی](docs/14-REQUIREMENTS_BASELINE.md)، [ممیزی سؤال‌ها](docs/10-OPEN_QUESTIONS.md) و [دفتر تصمیم‌ها](docs/11-DECISIONS.md) را ببینید.

ساختار، گردش کار و نام وضعیت‌هایی که برچسب «پیشنهادی» دارند برای بررسی تهیه شده‌اند. وضعیت «نیازمند تأیید» یعنی اجرای بخش وابسته به پاسخ توسعه‌دهنده است. قاعده یا نیاز قطعی از شرح تأییدشده پروژه ثبت شده است.
