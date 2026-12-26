# InsuranceClaims | خسارت بیمه
سامانه فارسی RTL چندمستاجری برای ثبت حادثه، ارزیابی، درخواست خسارت، ثبت پرداخت بیرونی و خاتمه. ASP.NET Core و Blazor Web App Interactive WASM روی .NET 10، EF Core و SQL Server، REST/OpenAPI. یک Repository و Host مشترک؛ دو مسیر توسعه مستقل.

## شروع سریع
1. `PRD.md` و `PLAN.md` (هدف و اولویت)، `AGENTS.md` (قواعد کوتاه)، `HANDOFF.md` (شروع)، `docs/GIT_COLLABORATION.md` (شاخه/Push/PR).
2. `docs/LOCAL_TESTS.md` برای SDK، Build، SQL، Dev App و Browser. برای جزئیات محیط `docs/PROJECT_SETUP.md` و `docs/deployment-configuration.md`.
3. `CHECKLIST.md` وضعیت قابلیت‌ها؛ `PROGRESS.md` گزارش ادغام؛ `docs/handoff/backend.md` و `frontend.md` گزارش نفرات.

## ساختار
- `src/Modules/` ماژول‌های Backend؛ `src/Web/InsuranceClaims.Host/` میزبان API و انتشار مشترک؛ `src/Web/InsuranceClaims.Client/` Blazor و HTTP adapter؛ `tests/`؛ `scripts/`.
- `src/Web/InsuranceClaims.Host/wwwroot/openapi/` قراردادهای JSON (auth/cases/members/setup و قابلیت‌های بعدی).
- `develop` ادغام روزانه؛ `dev/backend` مسیر Backend؛ `dev/frontend` مسیر Frontend؛ `main` نسخه تحویل.

`docs/14-REQUIREMENTS_BASELINE.md`، `docs/22-ARCHITECTURE_BASELINE_AMENDMENT_V1.1.md`، `docs/29-DATABASE_BASELINE.md` و `docs/30-TECHNOLOGY_BASELINE.md` منابع مصوب‌اند؛ این برنامه اجرایی سبک جایگزین تاریخچه محصول یا امنیت نیست. نسخه اولیه با providerهای Dev و داده ساختگی به معنای آمادگی Production نیست. وضعیت زنده از شاخه/شواهد جدید، نه ZIP یا اعداد قدیمی.
