# همکاری دو توسعه‌دهنده و عامل‌ها

`../AGENTS.md` سیاست مشترک است. `../PLAN.md` اولویت تحویل. از فرایندهای تکراری قبلی صرف‌نظر شود؛ قواعد محصول و شواهد واقعی برقرار.

| مسیر واقعی | مسئول تغییر |
|---|---|
| src/Modules/** ، src/Shared/** | مسئول Backend |
| src/Web/InsuranceClaims.Host/ (Program.cs، ApplicationComposition، Bootstrap، Security، Persistence، Messaging و API) | مسئول Backend |
| src/Web/InsuranceClaims.Host/wwwroot/openapi/** | مسئول Backend؛ تغییر قرارداد را زود اعلام کند |
| src/Web/InsuranceClaims.Client/** | مالک |
| src/Web/InsuranceClaims.Host/Components/** و wwwroot/app.css، tokens.css، shell.js و دارایی‌های بصری | مالک؛ تغییر رندر/امنیت با مسئول Backend |
| tests/InsuranceClaims.Client.Tests/** | مالک |
| tests/InsuranceClaims.Integration.Tests/**، Architecture.Tests، Setup.Tests | مسئول Backend؛ تست مرورگر مشترک با هماهنگی |
| scripts/**، Migration و ModelSnapshot | مسئول Backend؛ اسکریپت شخصی مالک بدون تغییر مشترک یا با توافق |
| global.json، InsuranceClaims.slnx، Directory.Build.*، NuGet.Config، تنظیمات مشترک و lock مشترک | مسئول Backend با اطلاع مالک؛ هر نفر lock پروژه خودش را در صورت نیاز هماهنگ کند |
| docs/handoff/backend.md و frontend.md | فقط صاحب همان مسیر |
| PRD/PLAN/AGENTS/CHECKLIST/PROGRESS/HANDOFF/CONTEXT/README | مالک (Integrator)؛ تغییر سیاست مشترک با اطلاع مسئول Backend |

کد مشترک لازم در یک پیام کوتاه هماهنگ شود تا دو نفر همزمان همان فایل را ویرایش نکنند. قرارداد OpenAPI تنها مرجع ارتباط، بدون ایجاد اسمبلی وابستگی Client به Domain. ابتدا قرارداد کمینه، سپس پیاده‌سازی Backend، سپس اتصال و تست UI. انتشار قرارداد به تنهایی قابلیت آماده نیست.

در پایان هر برش: وضعیت قرارداد، نام شاخه و SHA، مسیر/نمونه JSON ساختگی، Migration لازم، آزمون و مانع را در handoff مسیر خود ثبت و Push کنید. PR کوچک به develop. اختلاف قرارداد یا قاعده امنیت/مالی را هماهنگ کنید؛ کار مستقل را متوقف نکنید. هیچ نیاز به Task/ADR تازه برای تصمیم عادی و هیچ گزارش وزنی تکراری نیست. برای تاریخچه به Git و ADRهای مرتبط مراجعه کنید.
