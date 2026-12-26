# گزارش تلفیقی ادامه TASK-030 و آمادگی رأی Phase 04

**ثبت ۲۰۲۶-۱۲-۰۶، تهران.** ادامه مستنداتی TASK-030 طبق E7 تحویل شد. مالک در D1 تحویل اولیه را پذیرفت و شرط مستقل E5/E6 برای پذیرش مستنداتی ردیف‌های ۳ و ۴ محقق شد. **Phase 04 در جریان، ۹۰٪ داخلی، ۲۷٫۷۰٪ کل و ۱۹ از ۵۰ فعالیت.** Phase 01 تا 03 هر کدام ۱۰۰٪ و بسته‌اند. R02 برای مرور معماری و طرح رأی آماده است. تصویب نسخه، پذیرش ردیف ۵، تصمیم بازبینی مستقل، خاتمه و مجوز Phase 05 هر کدام باز هستند. تمام نتایج اجرایی این تحویل **NOT EVALUATED** هستند. [متن کامل R02](PHASE-04-TECHNOLOGY_BASELINE_CANDIDATE_V1.0-R02.md) · [مسیر اجرا و معیارها](PHASE-04-EXECUTION_PLAN.md) · [تصمیم‌ها](../11-DECISIONS.md)

## ثبت رأی‌ها و وضعیت تأیید انسانی

| ابلاغ و منشأ | ADR | اثر در این ادامه |
| --- | --- | --- |
| D1=A پس از تحویل اولیه | ADR-214 | پذیرش مستنداتی تحویل TASK-030، ثبت دائمی هر دو انحراف آن، بدون سهم. |
| D2=A پس از تحویل | ADR-215 | تعیین مشروط Playwright .NET + Chromium برای PDF محلی، جدا از T29-11 برای E2E. شرایط runtime و حقوق وابستگی و کیفیت از موعد قبلی خود پیروی می‌کنند. |
| D3=A پس از تحویل | ADR-216 | حفظ تمام ده شرط اختصاصی نشان و T29-09=B، همراه وعده دسترسی آینده. |
| D4=B و رأی بعدی C | ADR-217 | طرح پیشنهاد محدود معیار و پژوهش شاهد، سپس استخراج صرفاً خواندنی. |
| E1=A | ADR-218 | پذیرش خروجی موجود استخراج، با ثبت دائمی رخدادهای همان استخراج و محدودیت ارائه A تا C. |
| اعلام مستقل مالک درباره تلاش ناموفق | ADR-219 | ثبت دو انحراف تلاش ناموفق اخیر با عدم ثبت رأی، فایل و پیشرفت در آن تلاش. |
| E2=A، E3=A، E4=A | ADR-220/221/222 | معیارهای نافذ ردیف‌های ۳ و ۴، تفسیر تکمیلی ردیف ۵. متن پیشین و وزن‌ها محفوظ‌اند. |
| E5=A، E6=A | ADR-223/224 | پذیرش مشروط هر ردیف مستقل به معیار نافذ. مبنای ارزیابی فعلی جایگزین مبنای تاریخی ADR-207/208 شده است. |
| E7=A | ADR-225 | تکمیل مستنداتی در همان TASK-030 و نسخه R02، بدون وزن مستقل. |
| احراز مستقل E5 و E6 | ADR-226/227 | ۱۵٪ و ۲۰٪ داخلی، به‌ترتیب ۰٫۴۵ و ۰٫۶۰ واحد درصد پروژه. |

ADR-209 تا ADR-212 به ترتیب T29-01/02/03 = A/A/A، T29-04/05/06 = A/A/C، T29-07/08/09 = A/A/B، T29-10/11/12/13 = A/A/A/A را حفظ می‌کنند. D2 جدید تکمیل مستقل T29-06 و D3 جدید تأیید دوباره شرط‌های T29-09 است. D4 قدیم ADR-213 و D4 بعد از تحویل دامنه و زمان جدا دارند. [کارت‌ها](TASK-029-FRONTEND-UI-INTEGRATIONS-TESTING-DECISION-PACKAGE.md) · [متن لفظ‌به‌لفظ شروط در R02](PHASE-04-TECHNOLOGY_BASELINE_CANDIDATE_V1.0-R02.md)

## رخدادهای مستقل و حدود وارسی

| نوبت | آنچه ثبت شده | اثر و مرجع |
| --- | --- | --- |
| TASK-026 و TASK-029 | انحراف‌های تاریخی Git طبق دو گزارش تحویل و ADR-188/206. | همان سوابق نگهداری شدند. |
| تحویل اولیه TASK-030 | خواندن زودهنگام و موازی CONTEXT.md و HANDOFF.md همراه پیوست، خواندن %USERPROFILE%/.codex/RTK.md خارج از Workspace در اولین دسته. | رخداد تاریخی مستقل و پذیرفته‌شده با D1، ADR-214. |
| استخراج جداگانه طبق C | خواندن زودهنگام و موازی CONTEXT.md/HANDOFF.md و خواندن RTK.md بیرون Workspace در اولین فراخوانی استخراج. استخراج A تا C ارائه شد و بازتولید پیوسته D/E به‌دلیل ظرفیت پاسخ ارائه نشد. | رخدادهای استخراج جدا از تحویل، E1/ADR-218. بنا بر گزارش، بدون نوشتن، Git، شبکه، نصب یا آزمون. |
| آخرین تلاش ناموفق اعلام‌شده از سوی مالک | خواندن RTK.md خارج از Workspace و خواندن زودهنگام CONTEXT.md و HANDOFF.md. | رخداد مستقلی طبق ADR-219. طبق اعلام مالک هیچ رأی، تغییر فایل یا پیشرفتی در آن تلاش ثبت نشد. |
| تلاش پیشین برای مسیر تعیین‌شده در این گفت‌وگو | خواندن UTF-8 فایل تعیین‌شده با خطای پیدا نشدن مسیر پایان یافت. نوبت بعد مسیر پیوست خارج Workspace بود و باز نشد. | این دو اقدام جدا از رخداد اعلام‌شده ADR-219 هستند و تغییری ایجاد نکردند. |
| نوبت حاضر | عملیات آغاز با خواندن همان فایل مجاز و PowerShell بدون Profile انجام شد. نخستین نمایش ابزار بخشی را کوتاه کرد. بخش افتاده از همان فایل بازخوانی شد و پیش از بازکردن سایر اسناد مطالعه کامل بود. نخستین نمایش دسته‌ای برخی اسناد بعدی نیز کوتاه شد و نامزد و طرح در بازه‌های مستقل، سپس با شماره خط پیوسته، کنترل شدند. | دسترسی همین نوبت با خواندن/نوشتن مجاز محلی و وارسی ایستا انجام شد. فایل بیرونی، Git، شبکه، نصب، کد، SQL، Migration، آزمون و بازبینی مستقل انجام نشدند. هیچ مشاهده‌ای درباره Git Index ثبت نمی‌شود. |

[تحویل TASK-026](TASK-026-COMPLETION.md) · [تحویل TASK-029](TASK-029-COMPLETION.md) · [تحویل اولیه TASK-030](TASK-030-COMPLETION.md)

## معیار تاریخی و نافذ

| ردیف | معیار تاریخی عین طرح | معیار نافذ، نحوه احراز و اثر |
| --- | --- | --- |
| ۳ | ماتریس نسخه/مجوز، مدل رندر، RTL و متن دوجهته، برند و دسترس‌پذیری، راه خروج از اجزا، معیار اجرایی AC-069/070، بار سرد/گرم و بازگشت تاریخ. رأی مالک برای هر انتخاب و پذیرش ردیف. | E2، شاهد معتبر خانواده/شاخه/مجوز پایه، قابلیت تعیین‌کننده و قرارداد رندر، Client، فارسی/جلالی/RTL/White Label و Exit. AC-069/070/075 و کیفیت/کارایی و round-trip در موعد خود و بسته/گراف دقیق در 05 مجاز یا قبل از کار وابسته. نسخه، مجوز پایه و قابلیت Radzen/XLSX/PDF با P04-E01/05/06 و PDF با ADR-215 احراز مستنداتی شد. AC و حدهای واقعی در R02 بندبه‌بند آمده‌اند. |
| ۴ | برای هر ابزار یا عدم نیاز، سند قابلیت، نسخه، مجوز، امنیت، هزینه، امکان قرارداد و خروج و رفتار قطع. برای آزمون‌ها ماتریس AC/کنترل → لایه و محیط → شاهد مقصد. رأی جداگانه گزینه‌ها و پذیرش کامل ردیف. | E3، برای ابزار توسعه شاخه/مجوز پایه، محدودیت/هزینه/امنیت/خروج/قطع. برای ارائه‌دهنده نامشخص یا مشروط، قرارداد برنامه و وضعیت و شاهد/مسئول/موعد و توقف. انتخاب، پیاده‌سازی و فعال‌سازی وابسته در گرو گیت خود. هشت مسیر AC/کنترل تا شاهد مقصد در R02 و آزمون‌های اجرا‌نشده NOT EVALUATED. |
| ۵ | بازرسی ایستای پوشش چهار ردیف، سازگاری نسخه‌ها، ردگیری انتخاب/رد/تعویق، زمان شاهد و نبود مانع بازِ مؤثر بر پشته. رأی صریح به نسخه دقیق و پذیرش ردیف؛ بعد از آن رأی خاتمه و Checkpoint. | اصل معیار برقرار است. E4 نسخه دقیق را نسخه همین سند و حد فناوری را خانواده/شاخه سازگار و محدودیت‌های تثبیت می‌داند. Patch و گراف در موعد مجاز. پذیرش ۱ تا ۴، بررسی شواهد و ثبت انتخاب/رد/تعویق و نبود مانع تعیین‌کننده، پیش‌نیاز رأی مستقل ردیف ۵ هستند. |

[متن کامل عین E2/E3/E4 و نگاشت در طرح](PHASE-04-EXECUTION_PLAN.md) · [احراز بندبه‌بند](PHASE-04-TECHNOLOGY_BASELINE_CANDIDATE_V1.0-R02.md)

## تطبیق معیارهای نافذ و شواهد مقصد

مبنای پذیرش مستنداتی ADR-220/221 و شرط مالک ADR-223/224 است. وزن Export فقط در ردیف ۳ است. تحویل خصوصی از قرارداد ردیف ۴ استفاده می‌کند و وزن تکراری ندارد. هر سطر شاهد جدید از رجیستری P04-E و کارت تاریخی K29 استفاده می‌کند. «B» موعد و مانع همان کار وابسته را نگه می‌دارد. شاهد «A» اگر برای اصل طراحی یا فناوری لازم و ناموجود باشد همان ردیف را باز نگه می‌دارد. در این وارسی هیچ کسری از نوع A برای ردیف‌های ۳ و ۴ احراز نشد. مدارک قرارداد و تهیه عملیاتی پیش از رأی Provider لازم‌اند.

| مدخل و شاهد | ردیف، معیار و ADR | شاهد و نوع | خانواده/شاخه، نسخه و مجوز/هزینه | قابلیت، محدودیت، امنیت، خروج و قطع | نتیجه و گیت، مسئول، شاهد و توقف |
| --- | --- | --- | --- | --- | --- | --- |
| K29-01 / P04-E01 | ۳ · ADR-209 و E2 | B13–B21 · مستند اجزا، NuGet، مجوز و Issue | Radzen.Blazor 11.x، شاهد 11.2.2 با TFM net10.0 و Components و Components.Web هرکدام ≥10.0.10. MIT پایه با اجازه تجاری گزارش‌شده. تهیه، NOTICE و هزینه عملیات باز. | LoadData سروری، صفحه/فیلتر/مرتب‌سازی پس از حق جاری، keyboard/ARIA/RTL در Grid، دارایی محلی. پوشش واقعی فرم و Picker باز و Issue 2646 ورودی آزمون است. DTO و Tokens مستقل‌اند، شکست کنترل مبنای انتخاب خودکار بدیل نیست. | **DOCUMENTARY SATISFIED.** B · Patch هم‌سطح Host/Client، گراف، دارایی، advisories و تهیه با توسعه‌دهنده در 05 مجاز و قبل از تثبیت یا مصرف. جایگزینی و دارایی ممتاز به رأی مالک وابسته‌اند. Q-029 قبل از پیاده‌سازی مرتبط و Grid/keyboard/RTL/بار در 07/09 با QA. |
| K29-02 / P04-E02 | ۳ · ADR-209 و E2 | B15–B17/B22 · مستند پلتفرم و API | ‎.NET 10/Culture/ICU و PersianCalendar، شاهد خانواده با bannerهای متفاوت. مجوز و هزینه عمومی پلتفرم، بدون بسته تقویم اضافه. مجوز واقعی دارایی/فونت باز. | تبدیل تایپ‌دار و اعتبارسنجی جلالی، ورودی دستی، Asia/Tehran، تاریخ date-only و زمان UTC، حفظ رقم و صفر پیشرو، جداسازی bidi، ریال دقیق و نمایش تومان. خطای تبدیل واضح و تاریخ نامعتبر رد می‌شود، UI به Picker مقید نیست. | **DOCUMENTARY SATISFIED.** B · نسخه و داده ICU، فونت و مجوز پیش از استفاده وابسته با Frontend/حقوق. Picker فقط با شاهد واقعی جلالی و دسترس‌پذیری و مجوز مربوط، Q-029 نمونه برند پیش از پیاده‌سازی. دو برند، چهار دستگاه، round-trip و وزن ICU در 07/09. |
| K29-03 / P04-E03 | ۳ · ADR-209، FE-05 و E2 | B01/B22 · مستند پلتفرم/قرارداد محلی | HttpClient و DTO/Adapter دستی شاخه .NET 10. شاهد API عمومی با cache نسخه مختلط. بسته مولد و هزینه مجوز مستقل لازم نیست. | REST/OpenAPI هم‌مبدأ، Cookie/CSRF، Problem Details کم‌افشا، 401/403 بدون HTML، 404 قراردادی، If-Match/Idempotency در دامنه مصوب، لغو/Retry طبق اثر، پاک‌سازی داده خصوصی حافظه در خروج یا تغییر Tenant. قرارداد مستقل از UI و Adapter قابل تعویض. | **DOCUMENTARY SATISFIED.** B · توسعه‌دهنده ترکیب SDK/Host/Client و گراف/تهیه را در 05 مجاز احراز کند و پیش از مصرف تثبیت کند. 06/07/09 شاهد HTTP، نسخه قبلی Client و بازگشت هماهنگ؛ شکست سازگاری مانع انتشار نسخه وابسته. |
| K29-04 / P04-E04 | ۴ · ADR-210 و E3 | B08/B05 · راهنمای ASP.NET Core و مراجع DOC/AUD | ASP.NET Core Streaming 10.x با نوع و حد سروری، مجوز پلتفرم و بدون SDK آپلود اضافه. Store/Scanner/Key انتخاب نشده‌اند. قیمت/ظرفیت/حقوق موتور و SLA باز. | Store خصوصی، قرنطینه، اسکن، حفاظت کلید مستقل، رد مسیر اجرایی/نام ناامن، Audit B بادوام پیش از افشای مشمول، حق هر Range/Resume، نسخه ثابت. قطع اسکن/کلید/ممیزی fail-closed. تطبیق Orphan، خروج و Restore Manifest داده/فایل/کلید، نگهداری و Legal Hold. Data Protection نشست مستقل است. | **DOCUMENTARY SATISFIED.** B · عملیات/مدارک/امنیت/حقوق با توسعه Q-012/057، SDK/موتور/مجوز، محل، حذف، خروج، حق تجاری، rotation، حد و قطع را قبل از انتخاب، قرارداد و پیاده‌سازی اتصال احراز کنند. رفتار 06/08/09 و Restore قبل از انتشار در 09. |
| K29-05 / P04-E05 | ۳ · ADR-210 و E2 | شکاف ADR-174 · NuGet، مجوز، مستند SpreadsheetML و Excel | Open XML SDK 3.x، شاهد 3.5.1 MIT، Framework ≥3.5.1 با net10.0 و System.IO.Packaging ≥10.0.2 با MIT گزارش‌شده. Office و مجوز پولی SDK پایه لازم نیست. گراف نهایی، حقوق توزیع و هزینه منابع باز. | XLSX سروری تایپ‌دار، ۱۵ رقم معنادار Excel، شناسه و مبلغ طولانی در صورت لزوم به‌صورت متن دقیق سازگار با قرارداد فیلد. بدون فرمول/لینک از داده ورودی، RTL/واحد/تاریخ و scope/پوشاندن. قطع یا حد حافظه/ZIP بدون انتشار فایل ناقص. Adapter مستقل قالب؛ CSV شکاف مصوب را پر نمی‌کند. | **DOCUMENTARY SATISFIED.** B · توسعه‌دهنده پیش از تثبیت وابسته، شاخه/تهیه/NOTICE/گراف مجاز و حدود منابع؛ محصول/عملیات نمونه و سقف Q-054 قبل از پیاده‌سازی. QA در 07/09 شاهد AC-075 و 08/09 شاهد دقت/حجم/ابطال مربوط. |
| K29-06 / P04-E06 | ۳ · ADR-210، ADR-215 و E2 | شکاف ADR-174 · API، NuGet و متن مجوز، رأی مستقل D2 | Playwright .NET 1.x + Chromium محلی برای PDF. شاهد 1.61.0، netstandard2.0، Bcl.AsyncInterfaces ≥6.0.0، ComponentModel.Annotations ≥5.0.0 و System.Text.Json ≥6.0.10. MIT پایه و BSD-style ریشه Chromium با شروط و Notice؛ اجزای باینری و قلم/حق جاسازی و TCO باز. | Page.PdfAsync و print CSS، قالب مطمئن و مقادیر encode شده، منابع محلی، بدون outbound حتی redirect و زیربارگیری، جداسازی و sandbox با کمترین حق و حدود CPU/زمان/حافظه/هم‌زمانی. رد خروجی ناقص یا منابع نامجاز. Adapter قالب و تحویل خصوصی مستقل از موتور. | **DOCUMENTARY SATISFIED.** B · معمار/توسعه/امنیت/حقوق پیش از پیاده‌سازی وابسته جفت دقیق بسته/Chromium/OS/runtime، دریافت و به‌روزرسانی، Notices و مجوز تجاری/جاسازی، نبود درخواست بیرونی و شکل‌دهی فارسی/bidi/استخراج/جدول چندصفحه و منابع را احراز کنند. AC-075 و رفتار مقصد 07/09، آزمون خروجی حساس 08/09. |
| K29-07 / P04-E07 | ۴ · ADR-211 و E3 | B06 · مستند REST و وضعیت محدود IPPanel | HttpClient 10.x بدون SDK بیرونی اجباری. کاوه‌نگار سند ارسال/استعلام/OTP دارد. IPPanel فقط سرنخ؛ Provider و نسخه API، قیمت خط/الگو/پیام، SLA و حق تجاری باز. | IAM/NTF جدا، OTP با TTL و resend/شمارش و مصرف یک‌باره مصوب، Outbox پس از Commit و حق جاری گیرنده. Accepted/Delivered/Fault/Unknown تفکیک و Retry/Idempotency کنترل شوند. Adapter قابل تعویض، حداقل محتوا، راز و PII در Log ثبت نشوند. | **DOCUMENTARY SATISFIED.** B · عملیات/حقوق/امنیت و توسعه‌دهنده قبل از رأی Provider و کار وابسته سند حقوق/محل/حذف داده و خروج، دسترسی، credential، خط/الگو، قیمت و تحویل واقعی در محیط مجاز. محصول پیش از پیاده‌سازی نمونه Q-053 را می‌دهد. آزمون فیک 06، شاهد واقعی فقط با مجوز مقصد. |
| K29-08 / P04-E08 | ۴ · ADR-211 و E3 | B05/B06 · مثال Verification رسمی و مراجع ADR-087 | Adapter و اعتبارسنجی سرور روی پلتفرم 10.x، بدون SDK یا Provider انتخابی. Turnstile نمونه قابلیت است. نسخه Provider، حق/هزینه، پردازش و دسترسی ایران باز. | انقضا، action/context و replay و شمارنده ماندگار، credential سمت سرور، خطای فارسی دسترس‌پذیر و fail-closed مسیر مشمول. کنترل مستقل ضدخودکارسازی طبق ADR-087. خروج با جایگزینی Adapter فقط با شاهد و رأی. | **DOCUMENTARY SATISFIED.** B · امنیت/حقوق/عملیات پیش از رأی اتصال و کار وابسته شاهد حق/هزینه/دسترسی، حفاظت و حذف/خروج داده، مسیر دسترس‌پذیر و رفتار replay/قطع را بدهند. رفتار 06/07/09 و گیت هویت و انتشار حساس باقی‌اند. |
| K29-09 / P04-E09 | ۴ · ADR-211، ADR-216 و E3 | B22/شکاف Provider · سایت رسمی، محدودیت صفحه و رأی مالک | نشان فقط نامزد مشروط همراه نشانی دستی. صفحه عمومی Web/Mobile و هزینه مصرف و اعتبار آزمایشی ۲۰۰٬۰۰۰ تومان تا سه ماه را گزارش کرد. شاخه SDK رسمی سازگار، مجوز API تجاری، رایگان بودن، hard cap/بدون اضافه‌بها و دسترسی اثبات نشده‌اند. | Adapter مستقل با نمایش نقشه، انتخاب نقطه و ثبت مختصات در صورت احراز. حداقل افشا و دامنه Q-035. قطع/سهمیه/عدم احراز هزینه مسیر نقشه را متوقف می‌کند و نشانی دستی معتبر مستقل باقی می‌ماند. SDK وب فقط اگر رسمی/پایدار/سازگار باشد و interop محدود شرط مالک را احراز کند. | **DOCUMENTARY SATISFIED.** B · محصول و عملیات نمونه Q-035 و مالک دسترسی وعده‌داده‌شده، معمار/توسعه و حقوق/خرید سند نسخه و SDK، حساب مجاز، سهمیه سخت، حقوق تجاری، attribution و مبنای پردازش را قبل از تثبیت و پیاده‌سازی نقشه فراهم کنند. بدون احراز، نقشه مسدود و تصمیم درباره گزینه همان قابلیت به مالک برمی‌گردد. رفتار قطع و نقطه در 07/09. |
| K29-10 / P04-E10 | ۴ · ADR-190/212 و E3 | B09 · xUnit/Microsoft Learn/NuGet | MTP 2.x MIT با xUnit v3 بسته xunit.v3.mtp-v2، شاهد 3.2.2 روی net8.0 قابل مصرف در net10، Apache-2.0، core و assert =3.2.2 و analyzers ≥1.27.0. حالت native ‎.NET 10 حداقل 1.7 و همه پروژه‌ها سازگار؛ مخلوط v1/v2 مجاز نیست. | فیلتر، discovery و گزارش/کد خروج و پوشش مورد نیاز با حداقل داده و telemetry خاموش در محیط بی‌شبکه. صفر کشف شاهد موفق ایجاد نمی‌کند. استقلال سناریو از Runner؛ VSTest خودکار انتخاب نشده. افزونه گزارش/coverage مجوز و هزینه مستقل دارد. | **DOCUMENTARY SATISFIED.** B · توسعه/QA پس از مجوز 05 شاخه و Core/Adapter/extension/حقوق/تهیه و گراف واقعی را پیش از تثبیت بررسی کنند، شاهد 05/06 discovery، شمار، فیلتر، گزارش و کد خروج؛ شکست مانع اتکا به نتیجه است. |
| K29-11 / P04-E11 | ۴ · ADR-212 و E3 | B10/B11 · راهنمای Runner/Browser و NuGet | Playwright .NET 1.x MIT و Chromium/Firefox/WebKit. شاهد 1.61.0، netstandard2.0. Helper اختیاری Microsoft.Playwright.Xunit.v3 به Playwright/TestAdapter ≥1.61.0 و xunit.v3.extensibility.core ≥1.0.1. شواهد بسته در حد metadata و core مستقل از Runner است. | سناریوی قابل انتقال با selector معنایی، Trace/Screenshot فقط داده ساختگی پاک‌سازی‌شده، Cookie/CSRF و Host/Browser واقعی، پوشش RTL و نسخه. خطای باینری/Host یعنی شاهد E2E تولید نشده. کاربرد PDF و باینری آن مستقل‌اند. | **DOCUMENTARY SATISFIED.** B · توسعه و QA قبل از استفاده حقوق باینری و Notice، دانلود/OS و جفت package/browser و ترکیب واقعی xUnit/MTP و Helper در صورت نیاز را در محیط مجاز احراز کنند. Core برای ترکیب مستقل مستند است. 07/09 شاهد E2E. |
| K29-12 / P04-E12 | ۴ · ADR-190/212 و E3 | B09/B10 · مستند HTTP TestServer و تصمیم عدم نیاز | xUnit.net v3 و Microsoft.AspNetCore.Mvc.Testing 10.x، کوچک و تایپ‌دار. فیک کد پروژه و بدون مجوز/هزینه کتابخانه Mock جدا. ترکیب واقعی HTTP TestHost با SDK در گیت محیط. | فیک‌های زمان/SMS/Scanner/Storage مطابق قرارداد و با Fail/Timeout/Unknown/Cancel، داده ساختگی، بدون تماس زنده یا سهمیه تجاری. فیک قابل برداشت یا تعویض است و از رفتار Browser/Provider/SQL شاهد تولید نمی‌کند. bUnit/Mock صرفاً با شکاف و رأی. | **DOCUMENTARY SATISFIED.** B · توسعه و QA پیش از مصرف شاخه و گراف واقعی مصوب را بررسی کنند و در 06/07 پوشش خطا و تغییر اختیار را ارائه کنند. افزودن کتابخانه در گرو شاهد شکاف و رأی مستقل. |
| K29-13 / P04-E13 | ۴ · ADR-199/204/212 و E3 | B12=D25 · مستند EF Provider/Testing و Edition SQL Server | Microsoft.EntityFrameworkCore.SqlServer 10.x روی SQL Server 2019 به بعد، سطح مشترک 150. حقوق Developer Edition محدود به توسعه/آزمون طبق سند نمونه؛ Edition محلی/حقوق واقعی نامحرز. هزینه و حق محیط تولید جدا. | DB تست مستقل و داده ساختگی دو Tenant. پوشش قید/Guard/رقابت/تراکنش روی موتور واقعی و سوییچ محیط با قرارداد تست مستقل. تنظیم UseCompatibilityLevel(150) سطح DB را تغییر نمی‌دهد. SQLite/InMemory/TestServer جای شاهد موتور نیستند و Docker الزام ندارد. | **DOCUMENTARY SATISFIED.** B · توسعه‌دهنده در 05 مجاز نسخه/Edition/حقوق و Compatibility واقعی، سازگاری Provider و DB ایزوله را قبل از استفاده ثبت کند. قطع یا نبود جفت مانع اجرای تست موتور است. 06/08/09 شاهد رفتار؛ ظرفیت/Restore در 09 با عملیات. |

## رجیستری شواهد بیرونی گزارش‌شده از سوی معمار

شاهد هر P04-E در ۲۰۲۶-۱۲-۰۶ گزارش شده است. این ۱۳ گروه 47 ارجاع به 45 URL یکتا دارند. ADR-174 همچنان ۴۷ شناسه، ۴۶ URL و تساوی B12=D25 دارد. نسخه‌ها snapshot هستند. در ارجاعات Microsoft Learn برای بعضی صفحات bannerهای cache مختلط گزارش شد. Codex صفحات را باز نکرد و URL، تازگی Patch، entitlement، گراف واقعی، دریافت ایران، نصب و آزمون را مستقل احراز نکرد. ستون سوم محدوده ادعا و کسری همان شاهد است.

| شاهد و دامنه | نوع و مراجع گزارش‌شده | نسخه/ادعا و محدوده |
| --- | --- | --- |
| P04-E01 · K29-01 · E2 | B13–B21 · مستند اجزا، NuGet، مجوز و Issue · [پوسته NuGet](https://www.nuget.org/packages/Radzen.Blazor) · [متن MIT](https://github.com/radzenhq/radzen-blazor/blob/master/Radzen.Blazor/LICENSE.txt) · [مخزن رسمی](https://github.com/radzenhq/radzen-blazor) · [راه‌اندازی](https://blazor.radzen.com/get-started) · [WASM](https://blazor.radzen.com/get-started/wasm) · [LoadData](https://blazor.radzen.com/datagrid-loaddata) · [Grid](https://blazor.radzen.com/datagrid) · [دسترس‌پذیری](https://blazor.radzen.com/accessibility?rtl=false&theme=standard) · [تاریخچه](https://blazor.radzen.com/changelog?rtl=false&theme=standard) · [Issue 2646](https://github.com/radzenhq/radzen-blazor/issues/2646) | Radzen.Blazor 11.x، شاهد 11.2.2 با TFM net10.0 و Components و Components.Web هرکدام ≥10.0.10. MIT پایه با اجازه تجاری گزارش‌شده. تهیه، NOTICE و هزینه عملیات باز. |
| P04-E02 · K29-02 · E2 | B15–B17/B22 · مستند پلتفرم و API · [Globalization](https://learn.microsoft.com/en-us/aspnet/core/blazor/globalization-localization?view=aspnetcore-10.0) · [PersianCalendar](https://learn.microsoft.com/en-us/dotnet/api/system.globalization.persiancalendar?view=net-10.0) · [ICU](https://learn.microsoft.com/en-us/dotnet/core/extensions/globalization-icu) | ‎.NET 10/Culture/ICU و PersianCalendar، شاهد خانواده با bannerهای متفاوت. مجوز و هزینه عمومی پلتفرم، بدون بسته تقویم اضافه. مجوز واقعی دارایی/فونت باز. |
| P04-E03 · K29-03 · E2 | B01/B22 · مستند پلتفرم/قرارداد محلی · [Web API و HttpClient](https://learn.microsoft.com/en-us/aspnet/core/blazor/call-web-api?view=aspnetcore-10.0) | HttpClient و DTO/Adapter دستی شاخه .NET 10. شاهد API عمومی با cache نسخه مختلط. بسته مولد و هزینه مجوز مستقل لازم نیست. |
| P04-E04 · K29-04 · E3 | B08/B05 · راهنمای ASP.NET Core و مراجع DOC/AUD · [راهنمای Upload](https://learn.microsoft.com/en-us/aspnet/core/mvc/models/file-uploads?view=aspnetcore-10.0) | ASP.NET Core Streaming 10.x با نوع و حد سروری، مجوز پلتفرم و بدون SDK آپلود اضافه. Store/Scanner/Key انتخاب نشده‌اند. قیمت/ظرفیت/حقوق موتور و SLA باز. |
| P04-E05 · K29-05 · E2 | شکاف ADR-174 · NuGet، مجوز، مستند SpreadsheetML و Excel · [OpenXml 3.5.1](https://www.nuget.org/packages/DocumentFormat.OpenXml/3.5.1) · [Framework 3.5.1](https://www.nuget.org/packages/DocumentFormat.OpenXml.Framework/3.5.1) · [Packaging](https://www.nuget.org/packages/System.IO.Packaging) · [مخزن/مجوز](https://github.com/dotnet/Open-XML-SDK) · [دقت Excel](https://learn.microsoft.com/en-us/troubleshoot/microsoft-365-apps/excel/floating-point-arithmetic-inaccurate-result) | Open XML SDK 3.x، شاهد 3.5.1 MIT، Framework ≥3.5.1 با net10.0 و System.IO.Packaging ≥10.0.2 با MIT گزارش‌شده. Office و مجوز پولی SDK پایه لازم نیست. گراف نهایی، حقوق توزیع و هزینه منابع باز. |
| P04-E06 · K29-06 · E2 | شکاف ADR-174 · API، NuGet و متن مجوز، رأی مستقل D2 · [API Page و PDF](https://playwright.dev/dotnet/docs/api/class-page) · [بسته Playwright](https://www.nuget.org/packages/Microsoft.Playwright) · [MIT Playwright](https://github.com/microsoft/playwright-dotnet/blob/main/LICENSE) · [مجوز ریشه Chromium](https://chromium.googlesource.com/chromium/src/+/main/LICENSE) · [مرورگرها](https://playwright.dev/dotnet/docs/browsers) | Playwright .NET 1.x + Chromium محلی برای PDF. شاهد 1.61.0، netstandard2.0، Bcl.AsyncInterfaces ≥6.0.0، ComponentModel.Annotations ≥5.0.0 و System.Text.Json ≥6.0.10. MIT پایه و BSD-style ریشه Chromium با شروط و Notice؛ اجزای باینری و قلم/حق جاسازی و TCO باز. |
| P04-E07 · K29-07 · E3 | B06 · مستند REST و وضعیت محدود IPPanel · [REST کاوه‌نگار](https://kavenegar.com/rest.html) · [IPPanel، فقط سرنخ](https://apidoc.ippanel.com/) | HttpClient 10.x بدون SDK بیرونی اجباری. کاوه‌نگار سند ارسال/استعلام/OTP دارد. IPPanel فقط سرنخ؛ Provider و نسخه API، قیمت خط/الگو/پیام، SLA و حق تجاری باز. |
| P04-E08 · K29-08 · E3 | B05/B06 · مثال Verification رسمی و مراجع ADR-087 · [Verification نمونه Turnstile](https://developers.cloudflare.com/turnstile/get-started/server-side-validation/) | Adapter و اعتبارسنجی سرور روی پلتفرم 10.x، بدون SDK یا Provider انتخابی. Turnstile نمونه قابلیت است. نسخه Provider، حق/هزینه، پردازش و دسترسی ایران باز. |
| P04-E09 · K29-09 · E3 | B22/شکاف Provider · سایت رسمی، محدودیت صفحه و رأی مالک · [سایت رسمی](https://platform.neshan.org/) · [SDK، بدون جزئیات بیشتر](https://platform.neshan.org/sdk/) · [شرایط، بدون جزئیات بیشتر](https://platform.neshan.org/tos) · [قیمت، بدون جزئیات بیشتر](https://platform.neshan.org/pricing) | نشان فقط نامزد مشروط همراه نشانی دستی. صفحه عمومی Web/Mobile و هزینه مصرف و اعتبار آزمایشی ۲۰۰٬۰۰۰ تومان تا سه ماه را گزارش کرد. شاخه SDK رسمی سازگار، مجوز API تجاری، رایگان بودن، hard cap/بدون اضافه‌بها و دسترسی اثبات نشده‌اند. |
| P04-E10 · K29-10 · E3 | B09 · xUnit/Microsoft Learn/NuGet · [راهنمای xUnit](https://xunit.net/docs/getting-started/v3/microsoft-testing-platform) · [بسته 3.2.2](https://www.nuget.org/packages/xunit.v3.mtp-v2/3.2.2) · [Core 3.2.2](https://www.nuget.org/packages/xunit.v3.core.mtp-v2/3.2.2) · [بسته MTP](https://www.nuget.org/packages/Microsoft.Testing.Platform) · [راهنمای dotnet test](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-with-dotnet-test) · [حالت native MTP](https://learn.microsoft.com/dotnet/core/tools/dotnet-test-mtp) | MTP 2.x MIT با xUnit v3 بسته xunit.v3.mtp-v2، شاهد 3.2.2 روی net8.0 قابل مصرف در net10، Apache-2.0، core و assert =3.2.2 و analyzers ≥1.27.0. حالت native ‎.NET 10 حداقل 1.7 و همه پروژه‌ها سازگار؛ مخلوط v1/v2 مجاز نیست. |
| P04-E11 · K29-11 · E3 | B10/B11 · راهنمای Runner/Browser و NuGet · [Test runners](https://playwright.dev/dotnet/docs/test-runners) · [Browser](https://playwright.dev/dotnet/docs/browsers) · [Xunit v3 helper](https://www.nuget.org/packages/Microsoft.Playwright.Xunit.v3) · [Adapter 1.61.0](https://www.nuget.org/packages/Microsoft.Playwright.TestAdapter/1.61.0) · [بسته اصلی](https://www.nuget.org/packages/Microsoft.Playwright) | Playwright .NET 1.x MIT و Chromium/Firefox/WebKit. شاهد 1.61.0، netstandard2.0. Helper اختیاری Microsoft.Playwright.Xunit.v3 به Playwright/TestAdapter ≥1.61.0 و xunit.v3.extensibility.core ≥1.0.1. شواهد بسته در حد metadata و core مستقل از Runner است. |
| P04-E12 · K29-12 · E3 | B09/B10 · مستند HTTP TestServer و تصمیم عدم نیاز · [راهنمای TestServer](https://learn.microsoft.com/en-us/aspnet/core/test/integration-tests?view=aspnetcore-10.0) | xUnit.net v3 و Microsoft.AspNetCore.Mvc.Testing 10.x، کوچک و تایپ‌دار. فیک کد پروژه و بدون مجوز/هزینه کتابخانه Mock جدا. ترکیب واقعی HTTP TestHost با SDK در گیت محیط. |
| P04-E13 · K29-13 · E3 | B12=D25 · مستند EF Provider/Testing و Edition SQL Server · [Provider EF](https://learn.microsoft.com/en-us/ef/core/providers/sql-server/) · [راهبرد آزمون موتور](https://learn.microsoft.com/en-us/ef/core/testing/choosing-a-testing-strategy) · [Editionهای 2019](https://learn.microsoft.com/en-us/sql/sql-server/editions-and-components-of-sql-server-2019?view=sql-server-ver17) | Microsoft.EntityFrameworkCore.SqlServer 10.x روی SQL Server 2019 به بعد، سطح مشترک 150. حقوق Developer Edition محدود به توسعه/آزمون طبق سند نمونه؛ Edition محلی/حقوق واقعی نامحرز. هزینه و حق محیط تولید جدا. |

جزئیات محدودیت‌ها در ماتریس K29 ثبت است. صفحه IPPanel جزئیات خواندنی کافی نداد. سه صفحه SDK/شرایط/قیمت نشان در مشاهده معمار اطلاعات مستقل بیشتر از صفحه اصلی ندادند. به‌روزرسانی گزارش‌شده راهنمای Turnstile در ۲۰۲۶-۱۱-۱۶ به قابلیت نمونه تأیید سرور مربوط است. رجیستری Radzen تاریخ ۲۰۲۶-۰۸-۰۴ و Open XML SDK تاریخ ۲۰۲۶-۰۳-۱۸ را برای snapshot مشاهده‌شده گزارش کرد. سابقه Issue و نسخه‌های جدیدتر دیده‌شده بدون جزئیات قابل خواندن، شاهد وضعیت جاری یا توصیه Pin نیستند. مسیر VSTest خودکار و حق توزیع کلی باینری Chromium یا قلم از یک مجوز ریشه استنتاج نمی‌شوند.

## پوشش بررسی نامزد و طرح اولیه

| منبع و دامنه خواندن کامل | تغییر و کنترل در R02 و طرح |
| --- | --- |
| نامزد اولیه ۱–۱۱ | دامنه و اعتبار Requirements V1.0، معماری V1.0 و اصلاحیه V1.1 و مدل منطقی Database V1.0 با ۷۹ نامزد و ۱۲ نمای ERD. |
| نامزد اولیه ۱۳–۲۸ | موجودی کامل پایه پیش از TASK-029 و قرارداد ریال/تاریخ، تراکنش، حق جاری، ممیزی و اثر. |
| نامزد اولیه ۳۰–۶۱ | هر ۱۳ رأی، ۳۵ شرط عین متن، تکمیل مستقل PDF و حفظ نشان مشروط. |
| نامزد اولیه ۶۳–۸۳ | سابقه K29 و نسخه/مجوز/قابلیت گزارش‌شده، طبقه‌بندی گیت هر مدخل و شاهد مقصد. |
| نامزد اولیه ۸۵–۱۱۰ | نگاشت بندبه‌بند E2/E3، رأی‌ها و جایگاه Export در ردیف ۳. |
| نامزد اولیه ۱۱۲–۱۲۳ | هشت مسیر AC/کنترل → لایه و محیط → شاهد مقصد، همگی NOT EVALUATED. |
| نامزد اولیه ۱۲۵–۱۴۴ | ADR-181/103، گیت‌های تخصصی و امنیتی، Restore و مرز توسعه/ادغام/عملیات/حقوق. |
| نامزد اولیه ۱۴۶–۱۵۳ | وضعیت Phase 05 و تفکیک آماده‌سازی محیط از Provider و انتشار. |
| نامزد اولیه ۱۵۵–۱۷۳ | ماتریس پنج ردیف، سناریوهای درصد و آمادگی رأی نسخه. |
| طرح اجرا ۱–۴۰ | وزن‌ها و معیارهای تاریخی عین جدول، اصلاحیه جداگانه E2/E3/E4 و وضعیت جدید. |
| طرح اجرا ۴۱–۷۴ | توالی Task، شرط رأی جدا، موجودی فناوری، معیار مشترک و شرط جایگزینی حفظ شدند. |
| طرح اجرا ۷۵–۱۱۵ | گیت‌های مالی/داده/اتصال و پژوهش تاریخی، معیار نسخه و ترتیب بازبینی/خاتمه و Checkpoint حفظ شدند. |

متن نامزد اولیه در بازه‌های ۱–۵۴، ۵۵–۱۱۳ و ۱۱۴–۱۷۳ و طرح در دو بازه ۱–۵۷ و ۵۸–۱۱۵ به‌طور پیوسته مرور شد. بازخوانی شماره‌دار این دو متن و پرامپت انجام شد. خواندن و پردازش ایستای 44 سند مجاز از گروه‌های وضعیت/Task/مراجع پایه در 173 بلوک حداکثر ۶۴ خطی، مجموع 9657 خط، برای ثبت موجودی و ردگیری انجام شد. ارزیابی محتوایی بر بندها و شناسه‌های مؤثر در TASK-030 متمرکز بود. بررسی مستقل معمار از فایل تحویلی مرحله بعد است. [نسخه اولیه](PHASE-04-TECHNOLOGY_BASELINE_CANDIDATE_V1.0.md) · [گزارش تحویل اولیه](TASK-030-COMPLETION.md)

## آمادگی پنج ردیف و گیت‌های مقصد

| فعالیت و سهم | نتیجه و شاهد | اقدام باقی، مسئول، موعد و توقف |
| --- | --- | --- |
| ۱ · ۳۰٪ داخلی / ۰٫۹۰ پروژه | پذیرفته ADR-204، سند EF 10.x و 2019/150 و شروط ADR-199/200. | توسعه‌دهنده در 05 مجاز SDK/SQL نسخه/Edition/حقوق و Test DB. یکپارچه‌ساز قبل از ادغام مقصد تداخل/مالکیت، سطح و rollback. عملیات/حقوق پیش از تهیه/فعال‌سازی تولید حق و استقرار. |
| ۲ · ۲۵٪ / ۰٫۷۵ | پذیرفته ADR-205، قرارداد Backend/نشست و ADR-190/201/202. | توسعه و امنیت 06/08/09 شاهد Store، ابطال، CSRF، حق جاری و عدم افشا. حقوق/هویت پیش از فعال‌سازی مسیر حساس و انتشار. |
| ۳ · ۱۵٪ / ۰٫۴۵ | پذیرفته ADR-226. وزن Export فقط در ۳. | توسعه/محصول/حقوق Q-029/054 و تهیه و حقوق، PDF کیفیت، OS/runtime و قلم/حق جاسازی پیش از کار وابسته. QA 07/09 با AC-069/070/075 و بار سرد/گرم و تاریخ، 08/09 شاهد حساس Export. |
| ۴ · ۲۰٪ / ۰٫۶۰ | پذیرفته ADR-227. قرارداد و فناوری توسعه احراز مستنداتی شدند. | عملیات/توسعه/امنیت/حقوق و خرید، شرایط Provider پیش از رأی و کار وابسته. تهیه/ترکیب محیط در 05 مجاز، شاهد مقصد 06/07/08/09، آزمون‌ها NOT EVALUATED. |
| ۵ · ۱۰٪ / ۰٫۳۰ | باز. پیش‌نیاز چهار ردیف برقرار و بررسی ایستا با معیار E4 آماده ارائه به معمار است. مانع تعیین‌کننده برای اصل سازگاری یا فناوری در حد مستنداتی یافت نشد. | مالک پس از مرور معمار درباره همین نسخه دقیق و سپس ردیف ۵ تصمیم می‌گیرد. رعایت ترتیب بازبینی، خاتمه و Checkpoint دستی و مجوز جدا Phase 05 لازم است. |

زیرساخت آماده‌سازی Phase 05 **NOT VERIFIED** است. نسخه و حقوق SDK/SQL محلی و ایزوله بودن DB، گراف واقعی بسته‌ها/Notices/advisories و دریافت مجاز، Runner و باینری‌ها با توسعه‌دهنده و QA در 05 مجاز یا قبل از کار وابسته‌اند. اتصال Provider تا گیت همان انتخاب، کیفیت PDF پیش از کار وابسته و انتشار حساس پیش از شاهد تخصصی پابرجاست. عملیات و یکپارچه‌ساز برای خروج و برگشت ادغام، کلید/نسخه و سازگاری، Backup/Restore و حق مورد نیاز مسئول‌اند. تهیه سرور و Production با عملیات و حقوق/خرید است.

M7 در 06/08/09، Restore ایزوله AP-11/AC-089/ADR-137 در 09 پیش از انتشار و به مسئولیت عملیات و توسعه، همراه با تأیید بهره‌بردار، داده/فایل/کلید/حق/Audit/Receipt/Outbox و Replay کنترل‌شده پابرجاست. گیت مالی Q-016/017/024/051 با مالی/خسارت/حقوق طبق موعد وابسته، گیت امنیتی و هویتی و Legal Hold طبق ADR-103/Q-055/057/065 و گیت‌های قابلیت Q-018/028/044/050/063/066 بازند. [رجیستری تخصصی](TASK-025-TRACEABILITY.md) · [دفتر سؤال‌ها](../10-OPEN_QUESTIONS.md)

**وزن و سناریو.** ۲۵٪ مجموع فازهای بسته است. جمع وزن‌های پذیرفته‌شده Phase 04 برابر ۳۰+۲۵+۱۵+۲۰ = ۹۰ و سهم پروژه ۳ × ۹۰ ÷ ۱۰۰ = ۲٫۷۰ واحد درصد است. مجموع رسمی **۲۷٫۷۰٪** و تیک‌ها **۱۹ از ۵۰**. اگر فقط ردیف‌های ۱ و ۲ پذیرفته می‌ماندند ۵۵٪ / ۲۶٫۶۵٪ / ۱۷، با ردیف ۳ به‌تنهایی ۷۰٪ / ۲۷٫۱۰٪ / ۱۸ و با ردیف ۴ به‌تنهایی ۷۵٪ / ۲۷٫۲۵٪ / ۱۸ می‌شد. هدف پس از پذیرش ردیف ۵ و خاتمه ۱۰۰٪ / ۲۸٫۰۰٪ / ۲۰ است. [PLAN](../../PLAN.md) · [CHECKLIST](../../CHECKLIST.md)

## بسته پیشنهادی رأی‌های مستقل مالک

**وضع سند پیش از رأی.** R02 پس از بررسی محلی مستندات برای مرور معمار آماده است. رأی ردیف‌های ۳ و ۴ قبلاً با E5/E6 اعمال شد. برای رأی آینده، متن کامل R02 به همراه این گزارش باید در اختیار معمار قرار گیرد. اگر مرور مانع تعیین‌کننده جدیدی با شاهد نشان داد، رأی نسخه و ردیف ۵ تا حل همان مانع مطرح نشود. گزارش محلی جای دریافت و مرور فایل توسط معمار را نمی‌گیرد.

| ترتیب وابسته | رأی پیشنهادی آینده | شرط و اثر |
| --- | --- | --- |
| ۱ | تصویب دقیق Technology Baseline V1.0 بر مبنای همین Candidate V1.0-R02 | پس از مرور معمار. گزینه تصویب همین نسخه یا بازگرداندن با بند مشخص. ارجاع به SHA-256 ثبت‌شده نسخه. |
| ۲ | پذیرش ردیف ۵ | پس از تصویب همان نسخه و با معیار اصلی و تفسیر E4. پذیرش و سهم ردیف رأی جدا می‌خواهد. |
| ۳ | تصمیم مستقل درباره بازبینی طبق ADR-066 | پس از ارائه گزارش تکمیل، انتخاب «انجام بازبینی در دامنه مصوب» یا «صرف‌نظر». در صورت انتخاب بازبینی، یافته‌های اثرگذار و اصلاح احتمالی جداگانه بررسی شوند. |
| ۴ | خاتمه رسمی Phase 04 | پس از پذیرش ردیف‌ها و نسخه و انجام ترتیب مصوب بازبینی. Checkpoint دستی مالک طبق ADR-125 پس از خاتمه و پذیرش انجام می‌شود. |
| ۵ | مجوز مستقل Phase 05 | پس از خاتمه و شاهد Checkpoint و بررسی پیش‌نیازهای شروع. جزئیات نصب یا اجرای مجاز با مجوز متناظر در آن نوبت. |

[نسخه کامل پیشنهادی](PHASE-04-TECHNOLOGY_BASELINE_CANDIDATE_V1.0-R02.md) · [ترتیب تصمیم](PHASE-04-EXECUTION_PLAN.md) · [ADR-066 و ADR-125](../11-DECISIONS.md)


## فایل‌های تغییرکرده و وارسی ایستا

فایل‌های جدید `docs/tasks/PHASE-04-TECHNOLOGY_BASELINE_CANDIDATE_V1.0-R02.md` و `docs/tasks/TASK-030-CONSOLIDATED-REVIEW.md` هستند. فایل‌های به‌روز‌شده `PLAN.md`، `PROGRESS.md`، `CHECKLIST.md`، `CONTEXT.md`، `HANDOFF.md`، `docs/11-DECISIONS.md`، `docs/10-OPEN_QUESTIONS.md` و `docs/tasks/PHASE-04-EXECUTION_PLAN.md` هستند.

نسخه نامزد R02 با **71004 بایت و 238 خط** و SHA-256 برابر `3B7AAE55DE270E1C4062FD273FD8D6DCB609EC28C6C532C97B59B9B3971E8577` نسخه دقیق موضوع مرور و رأی آینده است. نامزد اولیه ۶۰۲۴۷ بایت و ۱۷۳ خط، همان هش زمان تحویل اولیه را دارد.

- با PowerShell بدون Profile، `Get-Content -Encoding UTF8`، `Get-FileHash` و تطبیق ایستای بایت و ساختار، ۲۷ مسیر فهرست اولیه و پنج فایل تکمیلی قبل و بعد هش شدند. ۲۷ هش نخست با گزارش تحویل اولیه همسان‌اند. هر ۳۲ فایل قبل و پس SHA-256 یکسان دارد. چهار فایل خط مبنا و مطالعه ADR-174 در این مجموعه‌اند. گزارش استخراج در محدوده مجاز فایل مستقل معرفی نکرده است. سوابق آن بر ابلاغ مالک متکی‌اند.
- پیشوند بایتی دفاتر ADR، پیشرفت و سؤال‌ها با نسخه قبل برابر است. بازگردانی افزوده‌ها و تغییرهای مجاز در پنج فایل دیگر در حافظه SHA-256 کامل قبلی را بازتولید کرد. جدول وزن و عبارات معیار در طرح همان متن قبلی‌اند.
- ۱۴ ADR تازه از ADR-214 تا ADR-227 با شناسه یکتا ثبت شد. در دامنه بررسی، ۸۸ وقوع پیوند محلی به ۲۹ فایل و ۱۰ ارجاع به سرعنوان (۳۹ مقصد/بخش یکتا) تطبیق شدند. پیوند محلی نامعتبر یافت نشد. ۴۷ ارجاع بیرونی گزارش معمار تنها در سند ثبت شدند.
- ۱۳ رأی و ۱۳ مدخل K29 در نامزد و گزارش، ۳۵ شرط عین متن با تطبیق ترتیب و ۳ اصلاحیه عین متن در ADR و طرح اجرا کنترل شدند. رجیستری ADR-174 شمار ۲۵ و ۲۲ شناسه و ۴۶ URL صریح یکتا دارد و B12 به D25 ارجاع می‌دهد. چک‌لیست ۱۰ گروه پنج‌ردیفی با ۱۹ تیک و وضعیت Phase 04 به ترتیب چهار تیک و یک ردیف باز دارد. جمع وزن‌های داخلی ۱۰۰٪ است.
- نخستین بررسی شمار رجیستری تاریخی الگوی کوتاه شناسه را به‌کار برد و شمار صفر نادرست داد. الگو با پیشوند کامل DB-REF و STACK-REF اصلاح و ۴۷ شناسه و ۴۶ نشانی بازشماری شد. نخستین کوشش ایجاد R02 روی پارامتر تابع UTF-8 پیش از نوشتن متوقف شد. پرانتز فراخوانی اصلاح و دو سند به‌طور کامل ایجاد و وارسی شدند. هشت مسیر آزمون سند **NOT EVALUATED** باقی‌اند. نتیجه وارسی به اسناد محلی و زمان بررسی محدود است.

| دفتر | بایت‌های پیشوند حفاظت‌شده | SHA-256 پیشوند پیش و پس |
| --- | ---: | --- |
| `PROGRESS.md` | 351187 | `746AE343752D32736665A9F15B6CF25FE87770EE6D60EFFE4E0874DC3F361E1A` |
| `docs/11-DECISIONS.md` | 376642 | `E573E22705C1E3E0BB04A3201DB43165C33CD1661B2CAA06193613F045D00C9B` |
| `docs/10-OPEN_QUESTIONS.md` | 112370 | `F59794948239324520E522EBFDD1CE6643A59471F9DBCDAD04E54087DC8ACB54` |

<details>
<summary>SHA-256 فایل‌های حفاظت‌شده پیش و پس</summary>

| فایل | SHA-256 پیش = پس |
| --- | --- |
| `docs/14-REQUIREMENTS_BASELINE.md` | `92B600FB0133D44423DCD74BBE29BE9B149F1958D587FDEE814B204F3E663CC7` |
| `docs/22-ARCHITECTURE_BASELINE.md` | `95DBFA9031A7039ABFF8528395B9D39E86A3640D52504C0B2C3A330660CCE0D6` |
| `docs/22-ARCHITECTURE_BASELINE_AMENDMENT_V1.1.md` | `37C540017C8E27C14B4E915E0D3E7D5265868D210F7E79EBEA68980B468472E8` |
| `docs/29-DATABASE_BASELINE.md` | `60BB12B09FCD5BBD00258DF79B868540FF8E49AD2B7A59ABC850290D907D2734` |
| `docs/tasks/PHASE-03-CLOSURE-CANDIDATE-FINAL.md` | `7765E7816316D69796C98235AC10FF446971AE832E832657A7D6B3102910F2EA` |
| `docs/tasks/PHASE-04-PRELIMINARY-TECHNOLOGY-STUDY.md` | `7798FC65A12FD35995B21D8B151FFFFF4A4B5B63BE44A724BCDE189203D7ED31` |
| `docs/tasks/TASK-025-DATA_DICTIONARY.md` | `E7E7AB58097D1F2C392379FE9C95F9D26E190AA510A512D6FC5DF2C3A0EF9F4E` |
| `docs/tasks/TASK-025-TRACEABILITY.md` | `5AC71034511D6B10257C733FF952DB7AD68A3646BC9E75FBC7B465DCD31A389B` |
| `docs/14-REQUIREMENTS_BASELINE_CANDIDATE.md` | `DD763155252810F4D305B63EA4D7FCB98E11E470B87CA7941473AFAA7B64906E` |
| `docs/22-ARCHITECTURE_BASELINE_AMENDMENT-CANDIDATE.md` | `4271437CDFF1BD5FF7AC0BD419518C05AF1CF96B5C297E7F9EDB87F6E929D150` |
| `docs/29-DATABASE_BASELINE-CANDIDATE.md` | `1FF696D9EE3529C1F1F88F7F9D0460657D2963B49080CBCB3547E16D65444D3D` |
| `docs/29-DATABASE_BASELINE-CANDIDATE-FINAL.md` | `99A3B22AB23C37371B394D619E948A6940EA96202D5BEBA28FCAD1BD27E41E1C` |
| `docs/29-DATABASE_BASELINE-CANDIDATE-R01.md` | `B9CA10BDD2DB5235ACD2E3D5F1023314922970B42F1908F9FF71E9FA0D6D6FF7` |
| `docs/29-DATABASE_BASELINE-CANDIDATE-R02.md` | `1386FA233D1F26E10CF5BB712D71063BBE31213A814F914911ED73FBED85F823` |
| `docs/tasks/TASK-025-Q024-LOGICAL-AMENDMENT-CANDIDATE.md` | `EE6D9156F3419FB954C3F6E4DF28DFCB0375FECFCBD38E947D34F9B6A89F6F88` |
| `docs/tasks/TASK-026.md` | `726BF499FE85392EBC9FA20E2EB209CB8F25C2BC344049D3A3C35AF63CA7AFCC` |
| `docs/tasks/TASK-026-COMPLETION.md` | `CC109B7B493EBEF26DD123D19C5B11B97A26869FA5915AFAA82BCDE64E5EC29F` |
| `docs/tasks/TASK-026-FIRST-TECHNOLOGY-DECISION-PACKAGE.md` | `D4E3525A0EBA071427215FB5F763B6D155669F5EAAAC91542C1CB4E92B9486F9` |
| `docs/tasks/TASK-027.md` | `574B5EB9EA0EE6FA7725DA880BB5B7EAE5D0C40E4D2BEAFD84AE1D329041A2A5` |
| `docs/tasks/TASK-027-COMPLETION.md` | `877F11D80A5C5C3D7DA61CDFA20D3757A3CAF943F43B9E5382BDB6E966C82956` |
| `docs/tasks/TASK-027-SQLSERVER-TECHNOLOGY-DECISION-PACKAGE.md` | `CB9B2E6916A00E2FC61260FE86C1E7A2DD4DDBE657731795624A22527DD84497` |
| `docs/tasks/TASK-028.md` | `66F72D754A569E5B82E8B90581E7C0E740E1FB6D23D0699A58DF47BD4E05035D` |
| `docs/tasks/TASK-028-BACKEND-AUTHENTICATION-DECISION-PACKAGE.md` | `C6BA6735ADC4A23619D2089244DFBB05ED4E71F11EC5277C9B0C3C60205606FF` |
| `docs/tasks/TASK-028-COMPLETION.md` | `70C29D36B06B4159FF7C6C418B99F6185630CE6185D005BF4180B9377E18CEE3` |
| `docs/tasks/TASK-029.md` | `14D586BCD11399385BE54F9AD2A7D8CE19721A4F4FC4C67F6BBEACE0CFCA036C` |
| `docs/tasks/TASK-029-COMPLETION.md` | `139E75C3757D838FE029AAC3251EF8B864AD8EBEA87896B0FF575D5EFF9F3C91` |
| `docs/tasks/TASK-029-FRONTEND-UI-INTEGRATIONS-TESTING-DECISION-PACKAGE.md` | `81013B94DA974EC3E3D8F2F1CEB49F0DD50EF662EE1DC1E7C64AE0B066AFB37F` |
| `docs/tasks/TASK-030.md` | `409868D64DA883F87B3B9AE87AD79401E02D935B6E5FB6B5542DEDA1F96CC9CB` |
| `docs/tasks/TASK-030-COMPLETION.md` | `97C5549FE7FAB40BF2A6BF239BE542AAD717D1A2B3B9635EC920B7550CDD3D06` |
| `docs/tasks/PHASE-04-TECHNOLOGY_BASELINE_CANDIDATE_V1.0.md` | `FEFC8067575BF1E93F800E583CE72464E222752FB20EB0D4CDCF56B358FAF923` |
| `docs/tasks/TASK-025-Q024-RESEARCH-EVIDENCE-REVIEW.md` | `FFEE9EBBD4F61ADAECA13B488FFB124005981D3407D87AEE69BB94614D8EE8D0` |
| `InsuranceClaims-Phase04-Consolidated-Completion-Prompt.md` | `EC1D3E1BA6ACE65F11D3F775AAE1DCA616442E625E76FB2A8BD945B252A13016` |

</details>
