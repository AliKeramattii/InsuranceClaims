# Backend handoff — عاطفه

## نقطه شروع (از گزارش‌های در دسترس)
- زیرساخت IAM/ORG/CASE/DOC/AUD موجود است؛ Git واقعی مقدم بر ZIP. طبق START-HERE در ZIP، API اعضا و CSP به phase-06-backend رسیده‌اند (`b73cd91`)، در فایل HANDOFF قدیمی‌تر هنوز feat/backend-members بدون commit توصیف شده بود. عاطفه آخرین SHA و کار جدید خود را اعلام کند.
- قرارداد `src/Web/InsuranceClaims.Host/wwwroot/openapi/members.json`: GET list/detail، POST افزودن حساب موجود، PUT roles، POST deactivate. نقش Broker/Operator/Assessor؛ ادمین از این مسیر تغییر نمی‌کند. CSRF، Idempotency-Key، ETag/If-Match، 412. ساخت حساب واقعی/دعوت، reactivation و تفویض مدیر هنوز نیازمند احراز/تصمیم مرتبط. فرمان‌های Dev ایجاد حساب و Grant موجودند.
- ZIP کد UI ea4f6a3 + اسناد مقصد است، نه Merge. 438 non-SQL PASS، 240 SQL Skip در اجرای بعدی Codex؛ اجرای تجمیعی مالک سه exit=1. علت دقیق معلوم نیست. تست SQL 516/516 مربوط به اجرای قبلی اعضاست، نه این نسخه.
- سقف 10 خودرو در رابط/API/EF گزارش شده؛ سقف V1 دو خودرو و دو راننده. Backend و قرارداد و validation همه مسیرهای ثبت/ویرایش/submit و پیش‌نویس‌های قدیمی را اصلاح کند؛ مدل توسعه‌پذیر و عدم حذف داده حفظ شود.
- ASM/CLM در ZIP اسکلت بودند؛ قبل از ساخت، GitHub تازه را بررسی کن. کار بعدی: P0-02/03/04/05/06 به ترتیب، API First؛ قرارداد هر قابلیت را از کد و قواعد PRD و state machines استخراج و Push کن. P1 نیز در صورت فرصت و ثبت ناتمام‌ها.

## گزارش جاری (عاطفه پس از هر برش جایگزین کند)
- Branch / SHA: نیازمند احراز
- Capability: P0-02/03 — اول قرارداد، بعد اجرا
- Contract file + endpoints + DTO/sample + permission/state/error: در انتظار
- Migration / setup / test fixture: در انتظار
- Build / tests PASS FAIL SKIP / SQL target: در انتظار
- Blocker / next step / message to Ali: در انتظار
