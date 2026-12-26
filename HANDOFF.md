# HANDOFF — آغاز همکاری موازی

از ۲۰۲۶-۱۲-۱۸ مالک محصول تنها توسعه‌دهنده است. تمرکز جاری روی [هشت بستهٔ Frontend](FRONTEND_COMPLETION_PLAN.md) است. وضعیت تحقق و شواهد جاری در [تحویل Frontend](docs/handoff/frontend.md) و گیت‌های باز Backend در [تحویل Backend به Frontend](docs/handoff/backend-to-frontend.md) ثبت شده‌اند. تقسیم کار زیر سابقهٔ مرحلهٔ همکاری است.

1. هر دو نفر روی سیستم خود `git status --short --branch`، `git worktree list` و `git fetch origin` را اجرا کنند. تغییرات Commit‌نشده را قبل از جابه‌جایی حفظ کنند. ZIP جای GitHub نیست.
2. مالک طبق `docs/GIT_COLLABORATION.md` کد موجود، UI و Track B را از Worktreeهای واقعی حفظ می‌کند، `develop` مشترک را آماده و بسته Markdown را یک‌بار Push می‌کند. مسئول Backend SHA آخرین کار خود را می‌دهد تا چیزی جا نماند.
3. مسئول Backend `docs/handoff/backend.md` و `PROMPT-BACKEND.md` را بخواند و ابتدا قرارداد CASE/DOC/ASM را اعلام کند. مالک `docs/handoff/frontend.md` و `PROMPT-FRONTEND.md` را بخواند و UI اعضا و پرونده را ادامه دهد.
4. هر Push با شناسه قابلیت، وضعیت قرارداد/API و تست همراه باشد. قرارداد واقعی OpenAPI مرجع UI است. توسعه و تست مستقل ادامه دارد؛ ادغام زود و کوچک.
5. سه Log آخر SQL را در سیستم مالک بررسی کنید؛ مشکل محیطی مانع کدنویسی مستقل نیست. دستورات و مسیرها در `docs/LOCAL_TESTS.md`.

مسیرهای مشترک و زمان Merge: `docs/GIT_COLLABORATION.md`. وضعیت تحویل اولیه: `CHECKLIST.md`. از گزارش‌های قدیمی درصد جدید استنتاج نکنید.
