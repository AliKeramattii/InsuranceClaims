# Frontend handoff — علی

- UI ورود/OTP، Home، CASE و فایل‌ها در feat/ui-polish از ea4f6a3 موجودند. fix محلی reset ورودی فایل در نسخه یکپارچه گزارش شد. 438 PASS، 0 FAIL، 240 SQL Skip؛ Chrome 1280/360 بخشی Host/API واقعی و بخشی mock؛ دو عضویت واقعی هنوز احراز نشده‌اند.
- Track B در Worktree جدا آغاز شده؛ وضعیت نهایی و SHA نامعلوم. کار محلی را قبل از ساخت شاخه جدید حفظ و Push کن؛ از دوباره ساختن قابلیت موجود خودداری کن. قرارداد members.json مرجع است: صفحه فهرست، جزئیات، افزودن حساب موجود، تغییر نقش و غیرفعال‌سازی، خطای 412 و کنترل دسترسی. حساب ایجادشده توسط Backend، نه ساخت حساب جعلی در UI.
- در سیستم علی SDK 10.0.403 در `C:\Program Files\dotnet` در حساب IC_Developer قابل دسترس است. E: وجود ندارد. سه log تجمیعی exit=1 هستند؛ Codex علت را از log محلی رفع کند. تست واقعی ناموفق را PASS ثبت نکن.
- از UI و Design System فعلی استفاده کن. همه APIها هم‌مبدأ، صفحات protected بدون prerender. نقش/tenant فقط نمایش UI نیست، Backend مرجع است. مبلغ ریال دقیق و نمایش تومان، تاریخ جلالی، RTL و responsive.
- بعد از اعضا، CASE/DOC و صف اپراتور، ارزیاب/گزارش، بیمه‌گر، مالی و خاتمه. همزمان با عاطفه بر اساس OpenAPI قرارداد پیشنهادی صفحه را بساز؛ قبل از تحویل API واقعی یا وضعیت blocked صریح.

## گزارش جاری (علی پس از هر برش جایگزین کند)
- Branch / SHA: نیازمند احراز
- Capability: P0-01/02
- Contract SHA / UI routes: در انتظار
- Build / Client tests / Browser real vs mock: در انتظار
- Blocker / next step / message to ATEFEH: در انتظار
