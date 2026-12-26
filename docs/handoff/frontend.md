# Frontend handoff

## ux/simplify · ۲۰۲۶-۱۲-۲۶

شاخهٔ محلی از `7064145`، Commitهای `6f67caf` تا `2186c6f`، بدون Push و Merge. مجوز، قاعدهٔ گردش کار و پایگاه داده تغییر نکرده‌اند. تنها افزودهٔ قرارداد، خواندن وضعیت ارزیابی است ([Backend](backend.md)).

- **قدم بعدی:** کادر `NextStepBox` در صفحهٔ پرونده، ارزیاب و بیمه‌گر مرحله، نوبت و یک دکمه را نشان می‌دهد. قاعده فقط در `CaseSteps` است. دکمه بخش را باز می‌کند و فرمانی اجرا نمی‌کند. «نوبت شما» فقط وقتی گفته می‌شود که سرور مجوز را تأیید کرده باشد، و خطای خواندن به حدس تبدیل نمی‌شود.
- **خواندن‌ها:** پیش‌نویس و پروندهٔ پایان‌یافته درخواست تازه ندارند. پروندهٔ تأییدشده یک خواندن وضعیت دارد و فهرست خسارت فقط وقتی خوانده می‌شود که ارزیابی پرونده را نگه نداشته باشد. اپراتور برای آن فهرست ۴۰۳ می‌گیرد که در Console دیده می‌شود و خطا نیست.
- **پنج تب:** کلید هر بخش و دکمهٔ `#case-tab-<key>` درون تب خودش مانده است. پیوند `cases/{id}?tab=<key>` همان بخش را باز می‌کند. درخواست مدارک از بررسی اولیه به مدارک رفت (`requests`). اسکریپت‌های مرورگر با `case-sections.mjs` بخش را باز می‌کنند.
- **واژه‌ها:** فهرست مصوب در [سیستم طراحی](../31-UI_DESIGN_SYSTEM.md). فایل خروجی گزارش (`ReportFile.cs`) هنوز واژه‌های قبلی را دارد.
- **تصاویر:** [پس از تغییر](../screenshots/ux-simplify/)؛ پیش از تغییر همان صحنه‌ها در [ui-refresh](../screenshots/ui-refresh/). ۱۴۸ نما در ۳۹۰ و ۱۴۴۰، روشن و تاریک، بدون سرریز.

آزمون اجراشده: Client ۳۳۲ موفق؛ `UiDesignTests` و `UiHostTests` ۷۸ موفق؛ سفرهای مرورگر foundation، assessment، claims، finance و portal در ریشه و `/insuranceclaims`، و دو سفر SQL پرونده و ارزیابی موفق. اجرا نشده: بقیهٔ آزمون‌های Integration، Architecture، Setup و `Test-V1Candidate.ps1`.

## V1-F04-UX03 · ۲۰۲۶-۱۲-۲۳

کد `1ed28f2` بر مبنای `e975c38`، ۹ Commit جدا، بدون تغییر قرارداد HTTP، مجوز، طرح پایگاه یا قاعدهٔ مالی. تغییرها: شناسهٔ کوتاه با رونوشت، کارت موبایل اعضا، تب و خلاصهٔ مالی پرونده در موبایل، دو فرم ثبت حادثه، نوار پاسخ عرضه، چیدمان کاربرگ ارزیاب، عنوان جدول‌ها، جداکنندهٔ فارسی، و حذف فراخوان‌های تکراری پوسته. [وضعیت و Backlog](../UI_UX_QUALITY_AUDIT.md) · [سنجش کارایی](../PERFORMANCE_BASELINE.md) · [تصاویر](../screenshots/v1-f04-ux03/)

| آزمون نهایی | PASS | FAIL | SKIP |
|---|---:|---:|---:|
| Client، Architecture، Setup | 236 | 0 | 0 |
| Integration با SQL، مرورگر و کارگر PDF (۱۰۸۴ آزمون متمایز) | 1079 | 5 | 0 |

- **پنج شکست** همگی در `SqlEnvironmentTests` هستند و بررسی می‌کنند که Login همان `IC_Developer` بدون نقش سرور باشد. این اجرا با حساب مالک روی LocalDB اختصاصی انجام شد و آن شرط را ندارد. پذیرش روی SQL Server 2019 با حساب محدود هنوز لازم است: `Test-V1Candidate.ps1` با SHA نهایی.
- پایگاه آزمون: `InsuranceClaims_Test` روی نمونه‌های جداگانهٔ LocalDB، سازگاری ۱۵۰، Windows auth و اتصال رمزگذاری‌شده با اعتبارسنجی گواهی. SQLEXPRESS و SQLSERVER2019 لمس نشدند.
- `ui-real.mjs` در عرض ۱۲۸۰ و ۳۶۰، در ریشه و زیر `/insuranceclaims` موفق شد. اسکریپت‌های مرورگر اصلاح شدند: `ui-portal` شناسهٔ کامل را در فهرست می‌جست، `ui-real` پیش از نمایش صفحه فیلتر را بررسی می‌کرد و `ui-assessment` جداکنندهٔ لاتین انتظار داشت.
- خروجی publish با هشت نقش در مرورگر بررسی شد. پیوندهای خانه و مدیریت هر نقش قبل و بعد یکسان‌اند.
- هنگام آزمون مرورگر، Build یا Publish دیگری در همان checkout اجرا نکنید. پوشهٔ `obj/Release` مشترک است و `dotnet.<hash>.js` نسخهٔ در حال آزمون از بین می‌رود.

## V1-F04-UX02 · ۲۰۲۶-۱۲-۲۳

کد `cbde748` بر مبنای `22826f2`، پنج Commit جدا، بدون تغییر قرارداد HTTP، مجوز، گیت یا Backend. ورود و OTP، سربرگ و منو، داشبورد کارگزار و فهرست پرونده بازطراحی شدند. بقیهٔ صفحات از نشان وضعیت، آیکن، دکمه و جدول مشترک بهره می‌برند. [کامپوننت‌ها](../31-UI_DESIGN_SYSTEM.md)، [Backlog F04-UX03](../UI_UX_QUALITY_AUDIT.md)، [تصاویر قبل و بعد](../screenshots/v1-f04-ux02/).

آزمون روی درخت پاک همین Commit: Release بدون هشدار، کل ۱۳۰۸، موفق ۹۲۳، شکست صفر، ۳۸۵ رد به‌دلیل نبود `IC_TEST_SQL` و متغیرهای مرورگر. این ۳۸۵ مورد اجرا نشده‌اند. مرورگر Chrome روی LocalDB ساختگی: ۱۳۲ نما برای همهٔ نقش‌ها در چهار عرض با سرریز صفر (قبلاً صفحهٔ اعضا تا ۹۹ پیکسل)، و ۵۶ بررسی موفق در سفر ورود، کد، منو، داشبورد، فیلتر، صفحه‌بندی، کنتراست و ارتفاع ۴۴. خطای Console همان ۴۰۱ و ۴۰۳ شناخته‌شدهٔ قبلی است. ورود سرد ۲۱۹ درخواست و ۲۵٫۶ مگابایت، برابر خط پایه. `ui-real.mjs` برای فیلتر جمع‌شونده تغییر کرد ولی بدون SQL اجرا نشد.

سازگاری با تیم سرور: مسیر، نام فیلد و درخواست‌های ورود و OTP عوض نشده‌اند. اتصال پیامک واقعی انجام نشده و با تیم سرور است.

## V1-F04-UX01 · ۲۰۲۶-۱۲-۲۲

کد جداکننده و زبانه `b1d4c1a`، محیط بازبینی و اسناد `a1189a3`، مبنا `96cd9ef`، بدون تغییر قرارداد HTTP، گیت، مجوز یا کد Production. نقطهٔ میانی کنار رقم در قلم فارسی صفر خوانده می‌شد و «ثبت‌شده · ۴» و «اعلان‌ها · ۱» در خانه چهل و ده دیده می‌شدند. ۷۹ مورد در ۳۱ فایل Client با دونقطه، پرانتز، «،» یا خط تیره جایگزین شدند و `UiDesignTests` بازگشت را رد می‌کند. زبانهٔ انتخاب‌شدهٔ پرونده زیر اشاره‌گر سفید روی خاکستری روشن بود. اکنون تیره‌تر می‌شود و سفر `assessment-navigation.mjs` حداقل ۴٫۵ را می‌سنجد. `IC_REVIEW_PORT` اختیاری اجرای میزبان بازبینی روی پورت دیگر را ممکن می‌کند.

سنجش Playwright روی LocalDB با broker در عرض‌های ۳۶۰، ۳۹۰، ۷۶۸ و ۱۴۴۰ و پنج مسیر: تضاد زبانه زیر اشاره‌گر از ۱٫۱۰ به ۱۵٫۰۰، جداکنندهٔ مبهم از ۶۴ به صفر، اسکرول افقی و کنترل بی‌نام پیش و پس صفر. Client برابر ۱۷۰ و کل آزمون‌ها ۹۱۶ موفق، صفر شکست و ۳۸۵ رد از اجرا به‌دلیل نبود SQL بود. سفر مرورگر SQL با اعتبارسنج تازه اجرا نشد.

محیط بازبینی: `Start-VisualReview.ps1` با `-Dataset Visual|Realistic|Performance` (۵۷، ۵۴۱ و ۱۰٬۵۰۱ پرونده، ۰٫۵ تا ۲۰ ثانیه تولید)، `-Port` با پوشهٔ Build جدا، `-NoBuild`، `-Mounted` و `-Cleanup [-WhatIf]` فقط برای پایگاه بیکار `InsuranceClaims_Review_<32hex>`. شانزده سناریوی ثابت S01–S16 با شناسهٔ قطعی و [نمایهٔ نقش و سناریو](../UI_VISUAL_REVIEW_GUIDE.md). [ممیزی UI/UX](../UI_UX_QUALITY_AUDIT.md) پانزده یافته، [خط پایهٔ کارایی](../PERFORMANCE_BASELINE.md) سه پروفایل و هشت کار. گلوگاه اصلی Backend: دیدپذیری اعلان همهٔ درخواست‌های Tenant را می‌خواند (P01، برای مسئول Backend).

آزمون: Release کل ۱۳۰۱، موفق ۹۱۶، شکست صفر، ۳۸۵ رد به‌دلیل نبود `IC_TEST_SQL` (روی `InsuranceClaims_Test` اجرا نشد). Build با `VisualReview=true` موفق. Launcher روی LocalDB با Build، Realistic، پایان عادی و حذف پایگاه، و `-Mounted -NoBuild` (مسیر پیشوندی ۲۰۰، ریشه ۴۰۴) بررسی شد. مرورگر Chrome 159: ۱۳۲ نمای چهارعرضی، سه اجرای perf و smoke یازده بررسی موفق (اعلان، مالی S01، فایل S08، گزارش S09، صف‌ها، ۴۰۴ تفکیک، اعلان شخصی). خروجی Excel و PDF به‌دلیل گیت انتشار 403 است و اندازه‌گیری نشد.

## V1-F04 · ۲۰۲۶-۱۲-۲۱

کد `d8f7221f9a9133bd20142b4f0e0bf664271b8854`، [مرور LocalDB و ۱۲ حساب](../UI_VISUAL_REVIEW_GUIDE.md)، [مقایسه و دارایی](../UI_ASSET_REVIEW.md)، قلم آسیب از شماتیک، Excel و روند نامزد، بدون تغییر قرارداد HTTP. Release و ۹۱۹ آزمون غیر SQL موفق، ریشه و پیشوند روی LocalDB بررسی شدند. [۱۹۲ نتیجهٔ SQL مالک فقط روی مبنای F03، موارد باز و مرز شواهد](../V1_RELEASE_READINESS.md). پذیرش دستی و انتشار بازند.

## V1-F03 · ۲۰۲۶-۱۲-۲۱

کد `8052bc470477f12bf07aab99b9be75f7f2f04f83`، پنل سرویس‌ها، قاب CAPTCHA و ثبت موقعیت پیش‌نویس. Client ۱۷۰ و شش اجرای متمایز مرورگر با API ساختگی و کنترل TLS موفق بودند. [پذیرش SQL مالک مختص R01](../V1_RELEASE_READINESS.md) است. [ورودی‌های واحد](../V1_F03_OWNER_CHECKLIST.md) و بررسی دستی F04 بازند.

## V1-F02-R01 · ۲۰۲۶-۱۲-۲۱

کد `f0593bf27c64b75af4348c38fdb8854a75534ed0` فقط زیرساخت آزمون را تغییر داد. پس از موفقیت شش مجموعهٔ SQL غیرمرورگری به گزارش مالک و شکست آغاز ارزیابی ریشه در ۳۶۰×۸۰۰، میزبان سفر مرورگر از HTTPS با HTTP/1.1 استفاده می‌کند. منشأ تغییر اعتبارسنج تأیید نشده است.

Restore و Release موفق، Client برابر ۱۶۹، Architecture برابر ۴۳، Integration آفلاین برابر ۸۱، رابط با API آزمایشی در دور دوم برابر ۱۰ و کنترل بارگیری و رد کلید دیگر در دو دور برابر ۴ اجرای موفق با صفر شکست و صفر رد از اجرا بودند. نتیجهٔ دور اول رابط نامعین است. [اجرای چهار سفر SQL با BrowserOnly و شواهد](../V1_F02.md) روی نسخهٔ جدید باز است. کار مستقل F03 قابل شروع است. پذیرش بصری F04 و موانع انتشار پابرجا هستند.

## V1-F02 · ۲۰۲۶-۱۲-۲۱

مالک اصلاح‌های R01 بر مبنای `831e70744c639987fb4ee65c597297a1e471cc2d` را پذیرفت. در SQL Server 2019 با IC_Developer، Claims برابر ۱۶ و Assessments برابر ۱۷، مجموع ۳۳ PASS، صفر FAIL و صفر SKIP، شامل هر چهار رگرسیون قبلی بود. لاگ مالک SHA checkout را مستقلاً چاپ نکرد. این شاهد به F02 یا کل نامزد تعمیم نمی‌یابد.

کد و آزمون `590dfedbe57c9d793401c3bb3791653cb8592263` روی `dev/backend-continuation` است. Blazor فرم‌های مؤثر، پیگیری نمایندگی، مسیر جانی، مانده‌ها، صفحه‌بندی و خروجی‌های مشروط را پوشش می‌دهد. Client ۱۶۹، Architecture ۴۳، Setup ۴ و آخرین نتیجهٔ ۱۰ سناریوی مرورگر Host با API مصنوعی PASS بود. سابقهٔ خطای گواهی و محدودیت SQL در [گزارش](../V1_F02.md) است. [تصاویر](../screenshots/v1-f02/) و [الگوهای آزمایشی](../samples/v1-f02/) برای بازبینی‌اند.

[ورودی‌های تخصصی](../V1_OWNER_DECISIONS.md) بازند. کار مستقل F03 قابل شروع است. پذیرش F04 و انتشار V1 انجام نشده است.

## V1-F01-R01 · بازآزمایی SQL · ۲۰۲۶-۱۲-۲۱

مالک روی `e957011ae58971988baaa66aa2aa45d1dd7165cd` با SQL Server 2019 و حساب IC_Developer نتایج زیر را گزارش کرد. چهار شکست اجرای کامل همان چهار مورد دو مجموعهٔ هدفمند بودند. زمان اجرای کامل حدود ۱۸ دقیقه و ۵۳ ثانیه بود.

| اجرای مالک روی V1-F01 | PASS | FAIL | SKIP |
|---|---:|---:|---:|
| Claims | 13 | 3 | 0 |
| Assessments | 16 | 1 | 0 |
| Integration با SQL از ۱۰۳۴ آزمون | 1028 | 4 | 2 |

دو SKIP مربوط به سفرهای اختیاری مرورگر SQL بودند. نتیجهٔ اجراهای مستقل مرورگر SQL اعلام نشده است. در R01 این سفرها و مرورگر کنترل‌شده اجرا نشدند. علت `ERR_CERT_VERIFIER_CHANGED` همچنان قطعی نیست. تشخیص، HTTPS، کنترل گواهی و مهلت‌ها ثابت ماندند.

R01 فقط [انتظار نام طرفین، پاک‌سازی پذیرش و رد و نوع خسارت دادهٔ ارزیابی](backend.md) را در آزمون‌ها اصلاح کرد و پوشش رگرسیون را گسترش داد. Restore با locked mode و NuGetAudit و Build در Release با صفر خطا و هشدار گذشتند.

| اجرای نهایی محلی R01 | PASS | FAIL | SKIP |
|---|---:|---:|---:|
| Client | 169 | 0 | 0 |
| Architecture | 43 | 0 | 0 |
| Setup | 4 | 0 | 0 |
| Integration آفلاین هدفمند | 228 | 0 | 0 |
| جمع | 444 | 0 | 0 |

اجرای هدفمند شامل OrganizationRelationshipAuthorityQueryTests، IntakeTests، AssessmentValidationTests، AuthorizationPolicyTests، TenantApiGateTests، TenantFilterModelTests، OpenApiContractTests و SchemaModelTests است. در بررسی جداگانهٔ انتخاب آزمون‌ها بدون IC_TEST_SQL، هر ۱۶ مورد Claims و ۱۷ مورد Assessments از جمله چهار حالت گزارش‌شده SKIP شدند. این ۳۳ مورد در جمع بالا نیامده‌اند. اجرای واقعی SQL روی R01 در این حساب ممکن نبود.

در PowerShell تازهٔ IC_Developer برای InsuranceClaims_Test دو دستور هدفمند را به ترتیب و جداگانه اجرا کنید. Claims شامل SqlOrganizationRelationshipTests، SqlClaimReviewCycleTests و دو مجموعهٔ مرتبط است. Assessments همهٔ SqlAssessmentTests به‌جز سفر مرورگر را می‌گیرد.

```powershell
Set-Location C:\Projects\InsuranceClaims
$sql = @{ Server = 'lpc:localhost\SQLSERVER2019'; DotnetRoot = 'C:\Program Files\dotnet' }
.\scripts\Test-SqlIntegration.ps1 @sql -Claims
.\scripts\Test-SqlIntegration.ps1 @sql -Assessments
```

انتظار برای بازآزمایی هدفمند ۱۶ و ۱۷ PASS با صفر FAIL و SKIP است. پذیرش V1-F01 تا دریافت شواهد SQL باز است. دستورهای مرورگر در بخش V1-F01 پایین صفحه مستقل‌اند. بازبینی طراحی به V1-F04 موکول شده است.

## V1-F01 · ۲۰۲۶-۱۲-۲۱

مبنای محلی و راه‌دور پیش از تغییر `e3a558865028f751b9f51510ad00e8b8706131c0` روی `dev/backend-continuation` بود. شناسهٔ تحویل همان commit حاوی این بخش است. طبق تأیید صریح مالک، UI-VISUAL-REVIEW-01 تا V1-F04 باز است. [مرز قابلیت‌ها و مراحل بعد](../V1_RELEASE_READINESS.md) و [قراردادها](backend.md) را ببینید.

### شواهد محلی

| مجموعه | PASS | FAIL | SKIP |
|---|---:|---:|---:|
| Client | 169 | 0 | 0 |
| Architecture | 43 | 0 | 0 |
| Setup | 4 | 0 | 0 |
| Integration بدون SQL، شامل ۱۰ آزمون مرورگر | 668 | 0 | 366 |
| جمع | 884 | 0 | 366 |

نتیجهٔ بالا مربوط به اجرای نهایی است. در اجرای قبلی آزمون بدون ناشر پس از اضافه شدن مسیر داخلی به اتصال DB نیاز پیدا کرد. در آزمون نبود هر دو مسیر، سیاست داخلی نیز از محیط همان آزمون خارج شد. ثبت سیاست‌های واقعی جداگانه بررسی می‌شود. در مرورگر، کلید تکراری مؤلفهٔ Blazor رفع و نوع محتوای خطای کنترل‌شده به application/problem+json اصلاح شد. آزمون‌های وابسته به SQL و سفرهای واقعی SQL در این محیط اجرا نشدند. پذیرش تأمین‌کنندگان و اجرای کامل نامزد نیز NOT RUN هستند.

Restore قفل‌شده با NuGetAudit و Build در Release گذشتند. آزمون‌های مرورگر از Host محلی HTTPS با Chrome و دادهٔ ساختگی استفاده می‌کنند. در ریشه و `/insuranceclaims`، اندازه‌های ۳۶۰×۸۰۰، ۳۹۰×۸۴۴، ۷۶۸×۱۰۲۴ و ۱۴۴۰×۱۰۲۴ پوشش داده شدند. نمونه‌ها در [فهرست دارایی‌ها](../FRONTEND_ASSETS.md) هستند. سناریوهای جدید شامل نبود مدرک هویت و ندادن رسید، ارسال و تصمیم تحویل، انتخاب کد، درخواست ارزیاب و انصراف از عرضه‌اند. صدور واقعی مدرک و تأیید نهایی طراحی آزموده نشده‌اند.

### خطای مرورگر SQL

در اجرای گزارش‌شدهٔ مالک، خطای `net::ERR_CERT_VERIFIER_CHANGED` برای فایل‌های Blazor پیش از هدایت ناشناس رخ داد. در مسیر SQL برای عرض‌های ۱۲۸۰ و ۳۶۰ هر بار یک Host و گواهی موقت جدید ساخته می‌شود. گواهی تا پایان همان Host باقی می‌ماند. دو عضویت در context جدا هستند. pin محدود به همان کلید آزمون از قبل وجود دارد. تداخل تغییر verifier با بارگیری اولیه فرضیه است. در این اجرا خطای مالک بازتولید نشد. خطای دسترسی حساب محدود هنگام بارگیری PKCS#12 در شروع Host محلی جداگانه بود و با اجرای مجاز بیرون sandbox برطرف شد.

در صورت شکست، نسخهٔ Chrome و Node، مرحله، مسیر نصب، عرض، تعداد دریافت و شکست runtime و زمان اولین تغییر verifier را از گزارش آزمون مقایسه کنید. دادهٔ نشست یا کد ورود را ارسال نکنید. کنترل HTTPS و انتظار هدایت حفظ شده‌اند. تغییر مهلت، تکرار خودکار و توقف زمان‌دار اضافه نشده است.

### بازآزمایی هدفمند

در PowerShell تازهٔ IC_Developer با Node و Chrome نصب‌شده، دستورات را جدا و سریالی اجرا کنید. ابتدا فقط دو سفر اول برای خطای گواهی کافی است. SQLSERVER2019 نمونهٔ مبنای پروژه است. در صورت استفاده از نمونهٔ جایگزین مصوب نام آن را به SQLEXPRESS تغییر دهید. پایگاه آزمون فقط InsuranceClaims_Test است.

```powershell
Set-Location C:\Projects\InsuranceClaims
$env:IC_TEST_CHROME = 'C:\Program Files\Google\Chrome\Application\chrome.exe'
$sql = @{ Server = 'lpc:localhost\SQLSERVER2019'; DotnetRoot = 'C:\Program Files\dotnet' }
.\scripts\Test-SqlIntegration.ps1 @sql -Browser
.\scripts\Test-SqlIntegration.ps1 @sql -Browser -BrowserMount
.\scripts\Test-SqlIntegration.ps1 @sql -Portal
.\scripts\Test-SqlIntegration.ps1 @sql -Claims
.\scripts\Test-SqlIntegration.ps1 @sql -Assessments
.\scripts\Test-SqlIntegration.ps1 @sql -BrowserAssessments
.\scripts\Test-SqlIntegration.ps1 @sql -BrowserAssessments -BrowserMount
```

برای اجرای کامل SQL شامل آزمون تکراری از `.\scripts\Test-SqlIntegration.ps1 @sql` در مرحلهٔ پذیرش استفاده کنید. اجرای کامل نامزد پس از تثبیت با `.\scripts\Test-V1Candidate.ps1 -ExpectedSha $sha` و SHA تأییدشدهٔ تحویل انجام می‌شود.

### بازبینی محلی

در پنجرهٔ جداگانهٔ IC_Developer روی محیط از قبل آماده‌شدهٔ InsuranceClaims_Dev، پس از کنترل مقصد و نسخهٔ پشتیبان Dev از دستورهای زیر استفاده کنید. برای نصب نخست، گام Secrets پیش از Migrate و Bootstrap پس از آن در Invoke-DevSetup لازم است. نبود گواهی محلی را با `dotnet dev-certs https --check --trust` بررسی کنید.

```powershell
Set-Location C:\Projects\InsuranceClaims
.\scripts\Invoke-DevSetup.ps1 -Step Migrate -DotnetRoot 'C:\Program Files\dotnet'
.\scripts\Start-DevApp.ps1 -DotnetRoot 'C:\Program Files\dotnet' -TestBrands
```

ورود عادی در https://localhost:7443/sign-in و برندهای آزمایشی در https://localhost:7443/b/test-a/sign-in و https://localhost:7443/b/test-b/sign-in هستند. برند مصنوعی به تنهایی شاهد مجوز ثبت نیست. کد ورود فقط در پنجرهٔ محلی باقی بماند. توقف با Ctrl+C است.

## FE-08-R01 · بازآزمایی ساخت درخواست دوم

- نتیجهٔ محلی پس از اصلاح در Release برابر **۴۰ PASS، ۰ FAIL، ۰ SKIP** در مجموعهٔ هدفمند مالی، ارجاع، نشست و CSRF، جمع مالی و اعتبارسنجی پاسخ بود. هر دو سفر مالی و ارجاع در ریشه و `/insuranceclaims` با Chrome، Host محلی و API مصنوعی در 360×800، 390×844، 768×1024 و 1440×1024 گذشتند. اجرای کامل Integration بدون SQL برابر **۶۶۲ PASS، ۰ FAIL، ۳۶۲ SKIP** شد. آزمون‌های هدفمند در این تعداد هم حضور دارند. پذیرش FE-08 باز است. برای بازآزمایی مالک، دستور بخش «بازآزمایی FE-08» را با SHA تأییدشدهٔ R01 اجرا کنید.

- مالک روی `67b49163100ec58144edc7f6d4d1400a6ac6e00d` برای Client، Architecture و Setup به‌ترتیب ۱۶۹، ۴۳ و ۴ PASS با صفر FAIL و SKIP گزارش کرد. Integration بدون SQL برابر ۶۶۱ PASS، ۱ FAIL و ۳۶۲ SKIP بود. مجموع **۸۷۷ PASS، ۱ FAIL، ۳۶۲ SKIP** است. Test-V1Candidate.ps1 پس از شکست BrowserExercisesFinanceWithoutSql در ریشه متوقف شد. SQL کامل و مرورگرهای SQL هر دو NOT RUN هستند. نتایج محلی FE-08 در بخش بعد مربوط به اجرای دیگری است.
- در ui-claims.mjs خط ۷۰ نسخهٔ قبلی، دومین کلیک روی `#create-claim` باید `POST /api/cases/{caseId}/claims` با ۲۰۱ ایجاد کند. clickFor پیش از کلیک، انتظار URL و روش را ثبت و سپس وضعیت را بررسی می‌کند. پاسخ ۲۰۱ در دادهٔ کنترل‌شده حاضر است. خطا پیش از تب مالی رخ می‌دهد.
- در اجرای تشخیصی عادی هر دو مسیر گذشتند، ولی در هر هشت ترکیب مسیر و اندازه، مانع قبلی هنگام `aria-busy="true"` قابل مشاهده بود. پس از PUT اقلام، ClaimWorkspace جزئیات را می‌خواند و منتظر Changed و بازخوانی فهرست BrokerClaims می‌ماند. در آزمایش موقت ۳۶۰×۸۰۰، تکمیل خواندن آمادگی را با فشردن دکمه و تکمیل خواندن فهرست را با رها کردن آن هم‌زمان کردیم. در هر دو مسیر دکمه بین pointerdown و pointerup غیرفعال شد، click و POST رخ نداد و انتظار ۳۰ ثانیه‌ای همان‌جا شکست خورد. از اجرای مالک فقط پشتهٔ خطا موجود است.
- اصلاح فقط در آزمون مشترک ارجاع و مالی است. بررسی همان متن مانع اکنون به `aria-busy="false"` در فضای درخواست وابسته است. در نتیجه بررسی نبود امکان ارسال و ساخت درخواست دوم پس از پایان بازخوانی انجام می‌شوند. ابزار تشخیصی و زمان‌بندی آزمایشی حذف شدند. مهلت، کنترل‌های امنیتی، پاسخ‌ها و بررسی‌های عملکردی حفظ شدند.

## FE-08 · ۲۰۲۶-۱۲-۲۰

- **پذیرش FE-07 توسط مالک** روی `84489f5eda3fb8946e29cd6179af331208beffbd` شامل SQL Portal با ۳۷ PASS، SQL FeatureFlags با ۱ PASS، SQL Claims با ۱۴ PASS و مرورگر Portal بدون SQL با ۲ PASS بود. هر چهار مجموعه صفر FAIL و صفر SKIP دارند. مجموع **۵۴ PASS، ۰ FAIL، ۰ SKIP** است. فقط دامنهٔ پیاده‌شدهٔ FE-07 پذیرفته شد.
- بر همین مبنا، assessments 0.4.0 اقلام خودرو و پیوند به پیوست گزارش نسخه‌دار را با مهاجرت `20261220010000_AddVehicleDamageItems` اضافه می‌کند. claims 0.7.0 صفحه‌بندی و `GET /api/cases/{caseId}/claims/financial-summary` را با حق مالی، قفل پرونده و ثبت افشا اضافه می‌کند. جمع از صفحهٔ فهرست مستقل است.
- بازیابی قفل‌شده با NuGetAudit، ساخت Release با صفر خطا و هشدار، publish محلی و تولید SQL موفق بود. Client با ۱۶۹، Architecture با ۴۳ و Setup با ۴ PASS، هر سه صفر FAIL و SKIP داشتند.
- اجرای نهایی Integration بدون SQL از ۱۰۲۴ مورد، **۶۶۲ PASS، ۰ FAIL، ۳۶۲ SKIP** داشت. ۱۰ آزمون مرورگر در همین تعداد محسوب شده‌اند. پوسته، ارزیابی، ارجاع، مالی و پورتال با Host محلی و API مصنوعی در ریشه و `/insuranceclaims` و اندازه‌های 360×800، 390×844، 768×1024 و 1440×1024 اجرا شدند. مجموع چهار پروژه **۸۷۸ PASS، ۰ FAIL، ۳۶۲ SKIP** است. شکست‌های اولیهٔ توکن طراحی، شمارندهٔ اعلان و انتخاب مرجع تکراری عکس اصلاح و دو timeout در اجرای نهایی تکرار نشدند.
- اجرای SQL به دلیل کنترل حساب پیش از اتصال رد شد. SQL کامل، مرورگر SQL در ریشه و پیشوند و تأمین‌کنندهٔ واقعی برای این نسخه **NOT RUN** هستند. [گزارش و شروط انتشار](../V1_RELEASE_READINESS.md) · [تصاویر](../screenshots/fe-08/) · [پرسش‌های باز و شواهد](../V1_OWNER_DECISIONS.md)

### بازآزمایی FE-08

در PowerShell تازهٔ IC_Developer با SDK پروژه، Node، Playwright، Chrome و دسترسی خواندن origin، SHA کامل تأییدشدهٔ پیام تحویل را وارد کنید. بررسی‌کننده هم‌خوانی SHA محلی و دور و پاکی فایل‌های رهگیری‌شده را می‌سنجد. از محیط تست مستقل و فقط InsuranceClaims_Test استفاده کنید.

```powershell
Set-Location 'C:\Projects\InsuranceClaims'
$sha = Read-Host 'Verified FE-08 commit SHA'
powershell.exe -NoProfile -File .\scripts\Test-V1Candidate.ps1 -ExpectedSha $sha
if ($LASTEXITCODE) { throw 'Candidate verification failed' }
```

[اسکریپت](../../scripts/Test-V1Candidate.ps1) ابتدا restore، build و چهار پروژهٔ آزمون را بدون SQL اجرا می‌کند. سپس Test-SqlIntegration.ps1 روی SQLSERVER2019 را به ترتیب بدون فیلتر، با Browser، با Browser و BrowserMount، با BrowserAssessments و در آخر با BrowserAssessments و BrowserMount اجرا می‌کند. برای هر مرحله SHA، تعداد PASS، FAIL و SKIP و علت موارد اجرا نشده را جدا ثبت کنید. آزمون تأمین‌کننده‌ها و تمرین بازگشت مستقل‌اند.

## FE-07 · ۲۰۲۶-۱۲-۲۰

- پذیرش مالک برای دامنهٔ پیاده‌شدهٔ FE-06 روی `6735461dfa5745b6e38b77d9fee412c90ce23057` ثبت شد. آزمون SQL مربوط به Claims، مالی و خاتمه ۱۴ PASS و مرورگر FE-06 بدون SQL دو PASS، مجموع ۱۶ PASS، صفر FAIL و صفر SKIP. این شواهد از مالک است و گیت‌های تخصصی را نمی‌بندد.
- بر همین مبنا، auth 0.12.0 و cases 0.12.0 برای ورود و خروج برنددار، پیگیری Grant مستقیم، تأیید و لغو با احراز تازه و پاسخ مدرک با ETag متصل شدند. notifications 0.1.0 صندوق شخصی و کارگزاری و reporting 0.2.0 گزارش‌های مجاز و داشبورد عملیاتی را تأمین می‌کنند. نشست نقش اعلام نمی‌کند. رابط از پاسخ مجاز هر مسیر استفاده می‌کند. سقف ۱۰۰ درخواست یا خطای مالی مانع نمایش جمع FE-06 است.
- بازیابی قفل‌شده با ممیزی فعال پس از دریافت تازهٔ دادهٔ NuGet و ساخت Release با صفر خطا و هشدار موفق بودند. ۱۶۹ Client، ۴۳ معماری، ۳۶ یکپارچگی بدون SQL و ۲ مرورگر، مجموع ۲۵۰ PASS و صفر FAIL و SKIP. مرورگر روی Host واقعی و API مصنوعی، ریشه و پیشوند، چهار اندازه، OTP، بازگشت به دامنهٔ اختصاصی، قرنطینه، قطع دسترسی، اعلان، مرور محلی و گزارش را بررسی کرد. [۲۴ تصویر نماینده](../screenshots/fe-07) · [دارایی‌ها](../FRONTEND_ASSETS.md)
- اجرای SQL این برش پیش از اتصال به دلیل حساب جاری متوقف شد. برای FE-08 کار مستقل قابل شروع است. ثبت شخصی فقط آماده‌سازی محلی است. نمایندگی، دریافت فایل شخصی، افشای جزئیات، مقصد اعلان، نگاشت واقعی، کاتالوگ، نشان، خروجی و پذیرش مقصد در [پرسش‌نامه و دفتر تصمیم‌ها](../V1_OWNER_DECISIONS.md) بازند. هیچ پیامک واقعی ارسال نشد.

### بازآزمایی FE-07

در PowerShell از ریشهٔ پروژه، با Chrome و Playwright نصب‌شده، SHA شاخه و آزمون‌های بدون SQL را بررسی کنید.

```powershell
Set-Location 'C:\Projects\InsuranceClaims'
git -c safe.directory=C:/Projects/InsuranceClaims rev-parse HEAD
git -c safe.directory=C:/Projects/InsuranceClaims ls-remote origin refs/heads/dev/backend-continuation
dotnet restore InsuranceClaims.slnx --locked-mode --force --no-http-cache -p:NuGetAudit=true
dotnet build InsuranceClaims.slnx -c Release --no-restore
dotnet test --project tests/InsuranceClaims.Client.Tests -c Release --no-build --no-restore
dotnet test --project tests/InsuranceClaims.Architecture.Tests -c Release --no-build --no-restore
dotnet test --project tests/InsuranceClaims.Integration.Tests -c Release --no-build --no-restore -- --filter-class InsuranceClaims.Integration.Tests.PersonalCaseQueryTests --filter-class InsuranceClaims.Integration.Tests.PersonalDocumentResponseQueryTests --filter-class InsuranceClaims.Integration.Tests.InAppNotificationTests --filter-class InsuranceClaims.Integration.Tests.NotificationTests --filter-class InsuranceClaims.Integration.Tests.OptionalFeatureTests --filter-class InsuranceClaims.Integration.Tests.OperationalReportQueryTests
$env:IC_TEST_CHROME = 'C:\Program Files\Google\Chrome\Application\chrome.exe'
$env:IC_FE07_SCREENSHOTS = Join-Path (Get-Location) 'artifacts\fe-07\screenshots'
dotnet test --project tests/InsuranceClaims.Integration.Tests -c Release --no-build --no-restore -- --filter-method '*BrowserExercisesPortalWithoutSql*'
```

برای پایگاه مستقل `InsuranceClaims_Test` در ترمینال حساب `IC_Developer` به‌ترتیب اجرا شود. Portal شامل ورود شخصی، پیوند مستقیم، پاسخ، قطع دسترسی، اعلان و جداسازی Tenant است. Claims گزارش پرداخت و ارجاع را نیز پوشش می‌دهد.

```powershell
Set-Location 'C:\Projects\InsuranceClaims'
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -Portal
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -FeatureFlags
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -Claims
```

## FE-06 · مالی، اعتراض و خاتمه

- مبنای FE-05 و پاسخ زندهٔ origin روی شاخهٔ dev/backend-continuation برابر `4e7a4950ed6b3b39aba9fbf246093ae9df31af5e` بود. دامنهٔ پیاده‌شده پذیرفته شد. مالک روی فضای کار پیش از کامیت SQL Claims برابر ۱۰ و مرورگر بدون SQL برابر ۲ PASS، هر دو صفر FAIL و SKIP گزارش کرد. SHA در خروجی این اجراها ثبت نشده بود.
- تب مالی و خاتمه جمع دقیق ریال و تومان و تفکیک درخواست‌ها، وضعیت نامعلوم، موانع سرور، صف مغایرت و سابقهٔ نسخه‌های خاتمه و بازگشایی دارد. جمع از خواندن‌های جداگانهٔ حداکثر ۱۰۰ درخواست به دست می‌آید. کنترل نهایی در تراکنش سرور انجام می‌شود. در جزئیات درخواست، پرداخت و سوابق، بررسی اختلاف، اعتراض روی نسخهٔ پاسخ و تصمیم‌های مجاز فعال‌اند. claims 0.6.0 و cases 0.12.0 مجوزهای مستقل، آمادگی لغو، شناسهٔ نسخهٔ پیوست و تاریخچهٔ ممیزی‌شدهٔ خاتمه را اضافه می‌کنند.
- مبلغ مطالبه و شناسهٔ تجاری قابل نمایش در DTO فعلی وجود ندارد. احراز رسید و گیرنده، اصلاح و ابطال، رفع نهایی، تعیین تکلیف، لغو و خاتمه تابع راستی‌آزماهای تخصصی‌اند. گزارش احرازنشده فقط مغایرت باز ایجاد می‌کند. چندگیرنده و مسیرهای تخصصی در [دفتر تصمیم‌های V1](../V1_OWNER_DECISIONS.md) پیگیری می‌شوند. بخش‌های مستقل FE-07 آمادهٔ شروع‌اند.
- بازیابی قفل‌شده با ممیزی فعال و ساخت Release بدون خطا و هشدار انجام شد. Client برابر ۱۵۷، معماری ۴۳، Integration هدفمند بدون SQL برابر ۱۸۴ و مرورگر ۲ PASS، همه صفر FAIL و SKIP. مرورگر با پاسخ‌های کنترل‌شده، ریشه و پیشوند، چهار اندازه، نمایش صفر با مانع باز، سابقهٔ اصلاح و ارسال اعتراض به نسخهٔ دوم را پوشش داد. [تصاویر](../screenshots/fe-06) · [دارایی‌ها](../FRONTEND_ASSETS.md)
- اسکریپت SQL پیش از اتصال به علت حساب جاری متوقف شد. اجرای زیر برای حساب IC_Developer و InsuranceClaims_Test است. فیلتر Claims اکنون SqlCaseReopenTests را هم اجرا می‌کند. شاهد SQL این برش باز است.

```powershell
Set-Location 'C:\Projects\InsuranceClaims'
git -c safe.directory=C:/Projects/InsuranceClaims rev-parse HEAD
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -Claims
```

بازآزمایی مستقل مرورگر با Chrome و Playwright نصب‌شده، روی دو مسیر نصب و با خروجی محلی

```powershell
Set-Location 'C:\Projects\InsuranceClaims'
$env:IC_TEST_CHROME = 'C:\Program Files\Google\Chrome\Application\chrome.exe'
$env:IC_FE06_SCREENSHOTS = Join-Path (Get-Location) 'artifacts\fe-06\screenshots'
dotnet test --project tests/InsuranceClaims.Integration.Tests -c Release --no-restore -- --filter-method '*BrowserExercisesFinanceWithoutSql*'
```

## FE-05 · ارجاع خسارت و پنل بیمه‌گر

- مالک اجرای تغییرات FE-05 را در فضای کاری پیش از کامیت تأیید کرد. **SQL Claims برابر ۱۰ PASS** و **مرورگر بدون SQL برابر ۲ PASS** بود. هر دو اجرا صفر FAIL و SKIP داشتند. پس از تأیید مالک، فقط شواهد آزمون در هندآف و برنامهٔ تکمیل ثبت شدند.

- کارگزاری در تب خسارت پرونده، درخواست‌های مستقل و نسخهٔ جاری هرکدام را می‌بیند. ایجاد با کلید یکتایی و ویرایش نسخه‌دار است. انتخاب نسخهٔ تأییدشدهٔ گزارش، گیرنده و اقلام پیشنهادی، جایگاه ثبت‌شدهٔ بیمه‌نامه و بیمه‌گر دارای رابطهٔ جاری به API وصل‌اند. آمادگی سرور پیش از ارسال خوانده می‌شود و ارسال فقط با ETag همان نسخه و بدون مانع فعال است. پاسخ نسخه، تاریخچه، بازنگری با مقصد ثابت و پیش‌نویس جایگزین با مرجع اصل قابل استفاده‌اند.
- صف بیمه‌گر با صفحه‌بندی سرور، فیلتر صفحهٔ جاری و باز کردن شناسهٔ دقیق کار می‌کند. جزئیات به نسخهٔ ارسالی همان بیمه‌گر محدود است و مرجع ثبت‌شدهٔ پوشش و گزارش، آغاز بررسی، پنج نوع پاسخ و سابقهٔ رسیدگی را نشان می‌دهد. ثبت مبلغ مصوب از مجوز مستقل، نسخهٔ شاهد و MFA تازه استفاده می‌کند و به ارائه‌دهندهٔ شاهد مصوب نیاز دارد. دسترسی با نقش عملیاتی جاری کنترل می‌شود. برآورد، مبلغ مصوب و پرداخت معتبر جدا نمایش داده می‌شوند.
- `claims.json 0.5.0` نسخهٔ جاری و مجوزهای عملیات موجود کارگزاری را به فهرست اضافه می‌کند. `insurer-claims.json 0.2.0` وضعیت صف و مرجع نسخه، تاریخچه و مجوزهای همان ارجاع را برمی‌گرداند. Migration لازم نیست. گیت‌های `IClaimReferralEvidence` و مدارک نسخه‌دار سرور برقرارند. محتوای حادثه، گزارش و مدارک برای کارتابل بیمه‌گر و انتخاب مدرک در درخواست منتظر قرارداد افشای نسخه‌دار است.
- **تصمیم‌های لازم V1.** برای Q-028/051 و B-04، کدام مرجع مصوب حق پوشش، هم‌پوشانی، استحقاق و فایل اسکن‌شدهٔ نسخه را اثبات می‌کند؟ پیشنهاد، نمونهٔ بی‌نام متخصص و ارائه‌دهندهٔ قابل ممیزی با اتصال به نسخهٔ دقیق است. گزینهٔ جاری، پیش‌نویس و نمایش مانع است. برای Q-037، کدام شاهد و مقام می‌توانند اصل دارای اثر مالی را تعیین تکلیف کنند؟ پیشنهاد، رویهٔ تأییدشدهٔ مالی و حقوقی پیش از فعال‌سازی مسیر استثناست. تا آن زمان، اصلاح وابسته به اثر مالی متوقف می‌ماند.
- برای تکمیل افشا و تحویل مستقیم، کدام داده و نسخهٔ فایل در هر مرحله برای کدام نقش گیرنده مجاز است و در لغو رابطه یا مقصد اشتباه چه کسی تحویل جاری را تعیین تکلیف می‌کند؟ پیشنهاد، نمونهٔ بی‌نام تحویل و ماتریس نقش، مرحله و شاهد مورد تأیید مسئولان کارگزاری و بیمه‌گر است. گزینهٔ جاری، کارتابل ارجاع و سوابق نسخهٔ مجاز است. تصویب، پیش‌نیاز قرارداد تحویل FR-032 و آزمون‌های افشا و دریافت نسخهٔ سند است.
- ثبت مستقیم بیمه‌گر FR-032 به Q-045/046/047 و قرارداد تحویل وابسته است. ثبت شخصی FR-002، نشان C-03/Q-035، ارزیابی جانی Q-063، اقلام ساختاریافته، پیوند عکس به قلم، رد عرضه، درخواست رسمی مدرک ارزیاب، دسترسی مجاز به طرفین و بیمه‌نامه، شواهد مالی و حقوقی و تأمین‌کننده‌های لازم در دامنهٔ V1 باقی‌اند. FE-06 می‌تواند نماهای مستقل مالی را بر قرارداد جاری آغاز کند و اقدامات مشروط به شاهد تابع گیت‌های مصوب‌اند.
- مبنای توسعه `275ea12d667b2e2bd2c2955ac9e8c79fc3abf0c2` است. Locked Restore با هشدارهای اتصال ممیزی NuGet و Release Build نهایی با صفر هشدار و خطا گذشتند. Client **۱۵۵ PASS**، Architecture **۴۳ PASS**، Integration هدفمند **۱۳۷ PASS**، همه با صفر FAIL و SKIP. در شمار Integration، مرورگر FE-05 و بازآزمایی پوسته و ارزیابی در ریشه و پیشوند با دادهٔ کنترل‌شده اجرا شدند. FE-05 چهار اندازه و ۱۸ تصویر را پوشش داد. اسکریپت SQL پیش از اتصال روی حساب عامل متوقف شد. [تصاویر](../screenshots/fe-05) · [دارایی‌ها](../FRONTEND_ASSETS.md)

فرمان SQL هدفمند مالک در PowerShell حساب `IC_Developer`:

```powershell
Set-Location 'C:\Projects\InsuranceClaims'
git -c safe.directory=C:/Projects/InsuranceClaims rev-parse HEAD
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -Claims
```

آزمون مرورگر روی Host واقعی با پاسخ‌های کنترل‌شده، در ریشه و `/insuranceclaims`:

```powershell
$env:IC_TEST_CHROME = 'C:\Program Files\Google\Chrome\Application\chrome.exe'
$env:IC_FE05_SCREENSHOTS = Join-Path (Get-Location) 'artifacts\fe-05\screenshots'
dotnet test --project tests/InsuranceClaims.Integration.Tests -c Release --no-restore -- --filter-method '*BrowserExercisesClaimReferralWithoutSql*'
```

## FE-04-R01 · بازآزمایی مرورگر ارزیابی

- **پذیرش نهایی مالک روی `275ea12d667b2e2bd2c2955ac9e8c79fc3abf0c2`.** هر دو اجرای `BrowserAssessments` در ریشه و پیشوند با ثبت صریح همین SHA، **۱ PASS / ۰ FAIL / ۰ SKIP** داشتند. ۱۶ آزمون SQL ارزیابی و ۳۶ آزمون SQL مدارک روی تحویل قبلی موفق شده بودند. نوع تغییر R01 زیرساخت آزمون و مستندات بود. نتیجهٔ ترکیبی **۵۴ PASS / ۰ FAIL / ۰ SKIP** است. گردش مالی پیاده‌شده پذیرفته شد و FE-05 آغاز شد. هشدارهای اتصال ممیزی NuGet در شواهد بازآزمایی ثبت شدند و ممیزی فعال ماند.

- مالک در بازآزمایی تحویل `2f914d7bbd3b29954de5b9366d92e6e2b0fc53f1` روی SQL Server 2019، `InsuranceClaims_Test` و حساب `IC_Developer`، برای ارزیابی **۱۶ PASS** و مدارک **۳۶ PASS** گزارش کرد. مرورگر SQL-backed در ریشه و `/insuranceclaims` هرکدام **۱ FAIL** داشتند. مجموع **۵۲ PASS / ۲ FAIL / ۰ SKIP** است. محیط مرورگر Playwright 1.61.0، Chromium 159.0.8154.108 و Node.js v26.13.0 بود. خروجی مالک SHA اجرا را مستقلاً ثبت نکرد.
- در پیشوند، `SignedInAsync` روی `HttpClient` با نشانی پایهٔ origin، مسیر مطلق `/api/auth/antiforgery` را بدون پیشوند فراخوانی می‌کرد. گیت `PathBase` پیش از مسیریابی ۴۰۴ می‌داد. آماده‌سازی نشست اکنون از پیشوند پیکربندی‌شدهٔ همان Host برای درخواست CSRF و URL مرورگر استفاده می‌کند. کوکی `__Host-` روی HTTPS و مسیر `/` صادر می‌شود. آزمون ریشه و پیشوند دریافت توکن از همین helper را پوشش می‌دهد.
- در ریشه، اجرای مالک در **۷۶۸×۱۰۲۴** هنگام انتظار برای `#case-tab-assessment` متوقف شد. بررسی کد نشان داد تب برای هر اندازه پس از بارگذاری موفق پرونده رندر می‌شود. هر viewport یک Host، مجموعهٔ تازهٔ دادهٔ SQL و contextهای مرورگر جدا دارد. گزارش قبلی پاسخ نشست یا پرونده و وضعیت رندر را در لحظهٔ شکست ثبت نکرده بود، بنابراین علت نخستین شکست تبلت هنوز قطعی نیست. آزمون جدید سند، نشست MFA، پروندهٔ باز و آماده، انتخاب تب و مجوز جاری کارگزار را صریحاً بررسی می‌کند. آزمون کنترل‌شدهٔ تبلت پاسخ ۴۰۳ و تأخیر در خواندن پرونده را پوشش می‌دهد. تشخیص خطا فقط مرحله، مسیر پالایش‌شده، viewport، وضعیت HTTP و نشانگرهای رندر را ثبت می‌کند.
- در اجرای محلی بدون SQL، آزمون پوسته در ریشه با `ERR_CERT_VERIFIER_CHANGED` هنگام دریافت منابع WASM و پیش از رندر Blazor شکست خورد. این شاهد یک مسیر ممکن برای همان نشانهٔ نبود رابط است. سفر ارزیابی پیش از بارگذاری WASM، نشست مرورگر را با یک درخواست HTTPS روی همان گواهی پین‌شده بررسی می‌کند. [تعریف خطای Chromium](https://chromium.googlesource.com/chromium/src/+/refs/heads/main/net/base/net_error_list.h#1052)
- Locked Restore با هشدارهای دسترسی به دادهٔ ممیزی NuGet موفق شد. Release Build با صفر هشدار و خطا گذشت. Client **۱۵۵ PASS**، Architecture **۴۳ PASS** و Integration هدفمند **۸۷ PASS** داشتند. هر سه مجموعه صفر FAIL و SKIP داشتند. بازآزمایی نهایی شامل چهار سفر مرورگر بدون SQL برای پوسته و ارزیابی در ریشه و پیشوند بود و اندازه‌های ۳۶۰×۸۰۰، ۳۹۰×۸۴۴، ۷۶۸×۱۰۲۴ و ۱۴۴۰×۱۰۲۴ را پوشش داد. پیش‌بررسی اسکریپت SQL در حساب عامل، پیش از اتصال به پایگاه، اجرای دوباره را متوقف کرد.
- تغییرات در زیرساخت آزمون و مستندات بودند. Q-063 و صلاحیت جانی، اقلام ساختاریافته، پیوند عکس به قلم، رد عرضه، درخواست رسمی مدرک توسط ارزیاب، افشای مجاز طرفین و بیمه‌نامه، آمادگی نشان و ثبت شخصی در دامنهٔ V1 باز می‌مانند.

فرمان‌های بازآزمایی در PowerShell حساب `IC_Developer`:

```powershell
Set-Location 'C:\Projects\InsuranceClaims'
git -c safe.directory=C:/Projects/InsuranceClaims rev-parse HEAD
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -BrowserAssessments
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -BrowserAssessments -BrowserMount
```

## FE-04 · ارزیابی مالی و گیت ارزیابی جانی

- داشبورد ارزیاب عرضه کم‌افشا، پذیرش با `Idempotency-Key`، صف تخصیص با فیلتر و صفحه‌بندی API، جزئیات حادثه در تخصیص فعال، شروع/انتظار/ادامه، پیش‌نویس ریالی، سند و عکس خصوصی، ارسال و اصلاح گزارش را پوشش می‌دهد. کارگزاری آمادگی، عرضه، پس‌گیری، تعیین تکلیف نوبت، تاریخچه پیشرفت و گزارش، بررسی و تأیید نسخهٔ معین و ارزیابی مجدد مالی از طریق عرضه یا تخصیص مستقیم را در تب ارزیابی پرونده دارد.
- `assessments.json 0.3.0` به پاسخ موجود `GET /api/cases/{caseId}/assessment` شیء `permissions` را اضافه می‌کند. سرور همان مجوزهای جاری فرمان‌ها را ارزیابی می‌کند. نمونه `{"permissions":{"manageOffers":true,"offerReassessment":false,"assignReassessment":false,"revokeAssignments":false,"resolveRounds":false,"reviewReports":false}}`. Migration لازم نیست. تأیید و اصلاح با نسخهٔ تخصیص و `If-Match` انجام می‌شود. گزارش ارسالی مراجع دقیق نسخهٔ پیوست را نمایش می‌دهد.
- شماتیک پنج‌نما و چک‌لیست همگام، انتخاب هر خودرو را به درخواست کاربر به شرح گزارش اضافه می‌کنند. شرح می‌تواند تعمیر، تعویض، خسارت مال ثالث و هزینه‌های پیشنهادی را ثبت کند. قرارداد فعلی فقط مبلغ کل دقیق ریالی، شرح و پیوست‌های سطح گزارش را ذخیره می‌کند. برای اقلام ساختاریافته، شناسهٔ پایدار قطعه/ناحیه، جزءهزینه، مرجع خودرو و پیوند نسخهٔ عکس به قلم، نمونهٔ گزارش و قرارداد ساختاریافته لازم است.
- `Q-063` و FR-015/026/049/050 بازند. سؤال مالک این است که کدام فیلدهای نمونهٔ گزارش جانی، گروه و نسخهٔ پیوست اجباری، مدرک صلاحیت و قواعد بازبینی باید تصویب شوند؟ پیشنهاد، نمونهٔ بی‌نام تأییدشدهٔ متخصص و ماتریس فیلد/پیوست/صلاحیت است. گزینهٔ دیگر ادامهٔ گردش مالی تا دریافت شاهد است. تصویب، پیش‌نیاز قرارداد و آزمون‌های افشا و نسخه‌بندی جانی است.
- سؤال قرارداد برای تکمیل دسترسی ارزیاب این است که کدام دادهٔ طرفین/بیمه‌نامه، فایل پرونده و تاریخچه باید در تخصیص فعال قابل مشاهده باشند و چه نوع درخواست مدرک یا رد عرضه قابل ثبت است؟ پیشنهاد، نمای کمینهٔ مقید به تخصیص با ممیزی خواندن، و قرارداد مشخص برای درخواست یا رد است. گزینهٔ جاری، ثبت انتظار مدرک توسط ارزیاب و درخواست رسمی از گردش کارگزاری است. تخصیص مستقیم فعلاً با شناسه حساب ارزیاب و کنترل صلاحیت سرور کار می‌کند.
- مبنای توسعه `e229a18ec3c7fcfbd0dbe3b392f0bbffdc4cf9d0` است. Locked Restore با هشدارهای دسترسی ممیزی NuGet و Release Build موفق شدند. Client **۱۵۵ PASS**، Architecture **۴۳ PASS** و Integration بدون اتصال SQL **۶۴۹ PASS / ۳۶۲ SKIP** داشتند. همه صفر FAIL داشتند. دو اجرای مرورگر FE-04 با پاسخ‌های مصنوعی در شمار Integration هستند. [تصاویر FE-04](../screenshots/fe-04) · [OpenAPI](../../src/Web/InsuranceClaims.Host/wwwroot/openapi/assessments.json) · [دارایی‌ها](../FRONTEND_ASSETS.md)

فرمان‌های مالک برای اجرای سریالی روی پایگاه مستقل `InsuranceClaims_Test` با حساب `IC_Developer`:

```powershell
Set-Location 'C:\Projects\InsuranceClaims'
git -c safe.directory=C:/Projects/InsuranceClaims rev-parse HEAD
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -Assessments
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -Attachments
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -BrowserAssessments
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -BrowserAssessments -BrowserMount
```

آزمون SQL پوشش رقابت پذیرش، افت صلاحیت جاری، محدودیت تخصیص، اصلاح و تأیید، پیوند نسخه پیوست و جداسازی Tenant را دارد. مرورگر SQL-backed روی نشست‌های آزمایشی واقعی برنامه، در هر دو مسیر و چهار viewport اجرا می‌شود. نتیجهٔ مالک و فرمان‌های بازآزمایی در بخش FE-04-R01 ثبت شده‌اند.

## FE-03-R01 · بازآزمایی بارگذاری و پیش‌نمایش عکس

- **پذیرش مالک** روی `e229a18ec3c7fcfbd0dbe3b392f0bbffdc4cf9d0` انجام شد. SQL مدارک **۳۶ PASS**، مرورگر ریشه **۱ PASS** و مرورگر `/insuranceclaims` **۱ PASS** داشتند. هر سه اجرا صفر FAIL و SKIP داشتند. هر دو سفر دسکتاپ ۱۲۸۰ و موبایل ۳۶۰ کامل شدند. گردش کارگزاری FE-03 پذیرفته شد و وابستگی‌های نشان و ثبت شخصی در برنامهٔ V1 باقی‌اند.

- مالک برای اجرای کامل SQL روی تحویل `df4f3cc8120ab39e4531f7bc8c6e11e3a503a3de`، **۱۰۰۷ آزمون، ۱۰۰۴ PASS، ۰ FAIL و ۳ SKIP** در **۱۵ دقیقه و ۲۰ ثانیه** گزارش کرد. سه Skip مربوط به آزمون‌های opt-in مرورگر و اسکرین‌شات بودند. خطای مالکیت مخزن Git مانع ثبت مستقل SHA اجرای مالک شد.
- هر دو اجرای SQL-backed، در ریشه و `/insuranceclaims`، **۰ PASS / ۱ FAIL / ۰ SKIP** داشتند. هر دو در عرض ۱۲۸۰ پس از HTTP 201 بارگذاری عکس و با URL صحیح، در خط `223:16` با `TimeoutError` متوقف شدند. احراز، انتخاب عضویت، برند، ایجاد، ویرایش و ثبت پرونده گذشتند. اجرای موبایل آغاز نشد.
- علت در هر دو مسیر و عرض ۱۲۸۰ با Host واقعی و پاسخ‌های کنترل‌شده بازآفرینی شد. وقتی پاسخ بازخوانی فهرست بعد از ۲۰۱ در انتظار بود، انتخاب‌گر عمومی خط ۲۲۲ تنها دکمهٔ موجود، پیش‌نمایش PDF قبلی، را باز کرد. انتظار تصویر در خط ۲۲۳ به پایان مهلت رسید. آزمون FE-02 تا بارگذاری و دریافت PDF پیش می‌رفت. آزمون R01 در ردیف همان عکس منتظر دکمهٔ پیش‌نمایش می‌ماند و بازنشانی ورودی، HTTP 200 با نوع `image/png` از مسیر خصوصی همان شناسه و رمزگشایی موفق تصویر را بررسی می‌کند.
- بازیابی قفل‌شدهٔ اولیه با هشدارهای NU1900 و NU1905 دربارهٔ دسترسی به داده‌های آسیب‌پذیری NuGet موفق شد. اجرای مجدد با دسترسی NuGet و Release Build با صفر هشدار و خطا موفق شدند. ممیزی NuGet فعال ماند.
- آزمون‌های R01 شامل **۱۵۵ Client، ۴۳ Architecture، ۴۵ گیت مدارک، ۱۰۳ گیت Tenant و ۲ اجرای مرورگر بدون SQL** موفق شدند. همه صفر FAIL و SKIP داشتند. آزمون مرورگر روی Host واقعی با پاسخ‌های کنترل‌شده، درخواست بارگذاری و CSRF، بازخوانی فهرست، دریافت و نمایش عکس را در ریشه و `/insuranceclaims` و اندازه‌های ۳۶۰×۸۰۰، ۳۹۰×۸۴۴، ۷۶۸×۱۰۲۴ و ۱۴۴۰×۱۰۲۴ پوشش داد. این نشست با حساب `CodexSandboxOffline` اجرا شد. تأیید SQL-backed به اجرای مالک با `IC_Developer` وابسته است.

فرمان‌های پذیرش FE-03 در PowerShell حساب `IC_Developer` روی `InsuranceClaims_Test` اجرا شدند. `-Attachments` فقط `SqlAttachmentTests` را اجرا می‌کند.

```powershell
Set-Location 'C:\Projects\InsuranceClaims'
git -c safe.directory=C:/Projects/InsuranceClaims rev-parse HEAD
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -Attachments
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -Browser
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -Browser -BrowserMount
```

## FE-03 · ثبت حادثه، مدیریت پرونده و بررسی اولیه

- مبنا پذیرش FE-02 روی `5b3a2e2cdffdbf025560331d61bd6eb1f35293b0` است. رابط روی `cases.json 0.11.0` متصل است. فهرست و صف بررسی از شناسهٔ دقیق، بازهٔ تاریخ ایجاد، وضعیت و آمادگی با `nextOffset` سرور استفاده می‌کنند. تاریخ جلالی برای ورود و نمایش و شناسه‌ها در جهت LTR هستند.
- پروندهٔ اصلی شش بخش حادثه و خودروها، طرفین، بیمه‌نامه، مدارک و تصاویر، بررسی و تاریخچه دارد. پیش‌نویس با `Idempotency-Key`، ثبت و اصلاح و عملیات نسخه‌دار با CSRF و `If-Match` انجام می‌شوند. اصلاح ثبت فقط با مجوز `CorrectRegistration` در پروندهٔ باز پیش از تأیید بررسی در دسترس است. فرم طرفین و پوشش بیمه‌نامه به قرارداد فعلی متصل است.
- مدارک با قرارداد خصوصی موجود بارگذاری و دریافت می‌شوند. مشاهدهٔ عکس و پیش‌نمایش PDF از مسیر دریافت ممیزی‌شده و فقط پس از وضعیت `Available` انجام می‌شود. در بررسی اولیه، درخواست مدرک، تأیید آمادگی، مقایسهٔ موارد مشابه و پیوند به پروندهٔ اصلی براساس مجوز و تصمیم انسانی انجام می‌شوند. [OpenAPI پرونده](../../src/Web/InsuranceClaims.Host/wwwroot/openapi/cases.json)
- تصاویر نماینده و منشأ فایل‌ها در [فهرست دارایی‌ها](../FRONTEND_ASSETS.md) آمده‌اند. تصاویر از Host واقعی با پاسخ‌های فقط‌خواندنیِ آزمون تهیه شده‌اند. نتیجهٔ مرورگر SQL-backed پذیرش FE-02 به نسخهٔ FE-03 تسری ندارد.
- Locked Restore و Release Build موفق شدند. Client برابر **۱۵۵ PASS**، Architecture برابر **۴۳ PASS** و Integration بدون SQL برابر **۶۳۸ PASS** بود. هر سه مجموعه صفر FAIL و SKIP داشتند. آزمون Integration پاسخ‌های احراز و مجوز، قرارداد پرونده، fallback نشانی دستی و مرورگر فقط‌خواندنی را پوشش داد. در اجرای محدود اولیه، واردکردن کلید HTTPS میزبان آزمون در پروفایل محدود ویندوز شکست خورد. اجرای مجاز با دسترسی کلید موقت موفق شد. [آزمون مرورگر](../../tests/InsuranceClaims.Integration.Tests/Browser/ui-foundation.mjs)
- پس از اصلاح نمای موبایل مدارک، اجرای نهایی UiDesign برابر **۲۴ PASS** و مرورگر بدون SQL برابر **۲ PASS** با صفر FAIL و SKIP بود. Playwright 1.61.0، Chromium 159.0.8154.108 و Node.js v26.13.0 در ریشه و پیشوند، چهار نمای فهرست، ثبت، مدارک و بررسی را در اندازه‌های ۳۶۰×۸۰۰، ۳۹۰×۸۴۴، ۷۶۸×۱۰۲۴ و ۱۴۴۰×۱۰۲۴ ثبت کردند. [هشت تصویر منتخب تحویل](../screenshots/fe-03)

| سؤال مالک | پاسخ پیشنهادی و گزینهٔ دیگر | اثر پیاده‌سازی |
|---|---|---|
| آیا حساب نشان، SDK رسمی سازگار، Search/Reverse، حق تجاری، سهمیهٔ سخت بدون اضافه‌بها، Attribution و مبنای پردازش مختصات طبق C-03/Q-035 تأیید شده‌اند؟ | پس از ثبت شواهد، از نشان و Flag مصوب با کنترل سمت سرور استفاده شود. گزینهٔ فعلی ادامهٔ ثبت دستی است. | نقشهٔ تعاملی با احراز آمادگی فعال می‌شود. نشانی دستی مستقل قابل ثبت است. |
| آیا مسئول محصول و حقوق، قرارداد ایجاد پروندهٔ شخصی FR-002 و حدود اثبات رابطه و نمایندگی را تأیید کرده‌اند؟ | انتشار قرارداد محدود با مقصد اجباری مشتق‌شده در سرور از وب‌سایت برنددار طبق ADR-257. تا آن زمان ثبت کارگزاری و مسیرهای شخصی موجود طبق مجوز مستقل استفاده شوند. | ثبت مستقیم شخصی وابسته به قرارداد و شواهد Q-006/038/050/055/065 است. |
| آیا پلاک/VIN، جست‌وجوی نام/پلاک یا ادغام اقلام و اصلاح تشخیص تکراری در این بسته لازم‌اند؟ | دامنهٔ فعلی شامل مدل خودرو، جست‌وجوی شناسه و پیوند هم‌کارگزاری است. گزینهٔ بعدی افزودن قرارداد نسخه‌دار با قواعد داده، مجوز و ممیزی مصوب است. | ثبت این داده‌ها و عملیات تکمیلی به قرارداد Backend وابسته است. |
| آیا ذخیره‌ساز و اسکنر واقعی در مقصد پذیرش مستقر و تأیید شده‌اند؟ | سناریوی R01 را روی DB آزمایشی اجرا کنید و شواهد مقصد را طبق فرایند Backend ثبت کنید. آزمون محیط آزمایشی برای پذیرش اتصال Frontend قابل استفاده است. | بهره‌برداری فایل خصوصی به اسکن و ذخیره‌ساز معتبر مقصد وابسته است. |

نتیجهٔ اجرای کامل SQL و فرمان‌های بازآزمایی هدفمند در بخش FE-03-R01 ثبت شده‌اند.

گردش متصل FE-04 و پذیرش SQL باقی‌مانده در ابتدای همین هندآف ثبت شده‌اند.

## FE-02 · احراز، مدیریت سازمان و برند

- پذیرش FE-02 طبق گزارش مالک تکمیل شد. HEAD محلی، مرجع upstream و پاسخ زندهٔ GitHub روی شاخهٔ `dev/backend-continuation` با SHA `5b3a2e2cdffdbf025560331d61bd6eb1f35293b0` تطبیق داشتند.
- مالک برای هر یک از `-FeatureFlags`، `-Browser` در ریشه و اجرای نهایی `-Browser -BrowserMount` در `/insuranceclaims`، **۱ PASS / ۰ FAIL / ۰ SKIP** گزارش کرد. کنترل مالکیت مخزن Git مانع ثبت مستقل SHA در دو اجرای نخست شد. اجرای نهایی روی پیشوند، SHA بالا را صریحاً تأیید کرد و پس از خطای گذرای `ERR_CERT_VERIFIER_CHANGED` در اجرای قبلی، سفر کامل SQL-backed را در عرض‌های ۱۲۸۰ و ۳۶۰ گذراند. دو عرض در اجرای موفق ریشه نیز گذشتند.
- محیط مالک شامل SQL Server 2019، پایگاه `InsuranceClaims_Test`، حساب `IC_Developer`، Playwright 1.61.0، Chromium 159.0.8154.108 و Node.js v26.13.0 بود.

- نسخهٔ مبنا `f76c8f3f7dfcd32ccabd969e0e7d9507bdb30977` با HEAD شاخهٔ `dev/backend-continuation` و SHA زندهٔ origin تطبیق داشت. مالک اجرای SQL-backed روی اصلاح R01 را برای هر دو مقصد ریشه و `/insuranceclaims` گزارش کرد. هر اجرا **۱ PASS / ۰ FAIL / ۰ SKIP** و دو عرض ۱۲۸۰ و ۳۶۰ موفق داشت. مسیر شامل OTP، دو عضویت، ثبت پرونده، پیوست، جداسازی Tenant و خروج بود. Playwright 1.61.0، Chromium 158.0.8127.108 و Node.js 26.13.0 در هر دو اجرا استفاده شدند. چهار اجرای قدیمی روی `da32550` جداگانه در بخش FE-01-R01 ثبت‌اند.
- تصمیم‌های مقصد ثابت ثبت شخصی از برند جاری، Flag اختیاری مختص Platform Super Admin، کاتالوگ مرکزی نسخه‌دار و حفظ مقادیر تاریخی، خروجی استاندارد، هویت Industrial و شماتیک/چک‌لیست همگام در [دفتر تصمیم‌ها](../11-DECISIONS.md) و [برنامهٔ تکمیل](../../FRONTEND_COMPLETION_PLAN.md) ثبت شدند.
- ورود کارکنان و انتخاب عضویت، اعضای کارگزاری و پوستهٔ Industrial حفظ شدند. ورود شخصی پیامکی از دامنه یا مسیر برند، حساب و خروج همهٔ نشست‌ها، پنل Platform Super Admin، اعضای بیمه‌گر، رابطه‌ها، تفویض، اشتراک و تاریخچه‌ها به قراردادهای نسخه‌دار متصل‌اند. ویرایش برند از پیش‌نویس تا انتشار، بازگردانی و بازنشانی با نسخه و مجوز انجام می‌شود. لوگوی مجاز از پیکربندی استقرار می‌آید. ثبت و فعال‌سازی دامنه از فرمان محلی ADR-257 انجام می‌شود. [موجودی قراردادهای پایه](backend-to-frontend.md#موجودی-api-برای-اتصال)
- قرارداد `feature-flags.json` و Migration `20261218110000_AddOptionalFeatureRegistry` پنج کلید مصوب را با سابقهٔ نسخه‌ای، پیش‌فرض پلتفرم و Override کارگزاری ثبت می‌کنند. Platform Super Admin برای هر تغییر از CSRF، `If-Match` و MFA تازهٔ مختص قابلیت و دامنه استفاده می‌کند. ممیزی تغییر هم‌تراکنش است. هر پنج کلید تا احراز آمادگی مستقل خاموش می‌مانند. گیت سمت سرور پیش از فراخوانی نشان و ارسال SMS کسب‌وکار اعمال می‌شود. مبنا ADR-048، FR-059 و AC-072 است. [حاکمیت مصوب](../11-DECISIONS.md#فهرست-مصوب-قابلیتهای-اختیاری--نسخهٔ-۱)
- Locked Restore و Release Build بدون هشدار موفق شدند. ۱۵۲ Client، ۴۳ Architecture و ۲۷۲ Integration هدفمند بدون SQL، در مجموع **۴۶۷ PASS / ۰ FAIL / ۰ SKIP**. پس از افزودن بررسی پنل مدیریت به مرورگر، اجرای دوبارهٔ زیرمجموعهٔ دامنه **۲۵ PASS / ۰ FAIL / ۰ SKIP** داشت. ورود کارکنان و ورود شخصی در کنار نمای قابلیت‌ها در چهار اندازهٔ ۳۶۰×۸۰۰، ۳۹۰×۸۴۴، ۷۶۸×۱۰۲۴ و ۱۴۴۰×۱۰۲۴ روی ریشه و `/insuranceclaims` ثبت شدند. تصاویر ورود شخصی و قابلیت‌ها در چهار اندازه بازبینی شدند. شواهد محلی در `artifacts/fe-02/` هستند. نمای مدیریت از پاسخ‌های فقط‌خواندنیِ ساختگی در خود مرورگر آزمون استفاده می‌کند.
- Vazirmatn، آیکون‌ها و توکن‌های Industrial بازاستفاده شدند. پیش‌نمایش رنگ برند با CSS موجود تکمیل شد. مجوز توزیع مراجع تصویری قبلی مستند نبود و فایل‌ها در محل اولیه حفظ شدند. [فهرست دارایی‌ها](../FRONTEND_ASSETS.md)
- فرمان‌های بازآزمایی پذیرش روی `InsuranceClaims_Test` در پایین آمده‌اند. آزمون Flag نسخه، MFA و دامنهٔ ممیزی را بررسی می‌کند.

```powershell
Set-Location 'C:\Projects\InsuranceClaims'
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -FeatureFlags
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -Browser
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -Browser -BrowserMount
```

| ورودی باز | اثر و اقدام مالک |
|---|---|
| OTP پیامکی و CAPTCHA | برای Adapter واقعی، آزمون و استقرار، Vendor و sandbox، فرستنده و قالب OTP، و hostname و Action کپچا را معرفی کنید. پیشنهاد این است که sandbox همان Vendor مقصد استفاده شود. اعتبارنامه را در مخزن مجاز آزمون قرار دهید. |
| آمادگی قابلیت‌های اختیاری | تنظیم و ممیزی نسخهٔ ۱ آماده است. برای روشن شدن هر کلید، شواهد آمادگی قابلیت، سرویس و مجوزهای مربوط را در بستهٔ همان قابلیت تأیید کنید. |
| دادهٔ اولیه و نسخهٔ کاتالوگ | مانع پیاده‌سازی کاتالوگ. پیشنهاد، تثبیت کدهای قراردادی موجود در نسخهٔ نخست با تاریخ اثر، پایان اعتبار برای انتخاب تازه و حفظ کد و نسخهٔ ثبت‌شدهٔ پرونده است. مالک فهرست نوع خسارت، پوشش و مدرک و قاعدهٔ جایگزینی را تأیید کند. برای کد تازه، نگاشت کد قبلی به جدید را هم مشخص کند. |
| دارایی برند و مقصد Tenant | برای انتشار و آزمون مقصد، نام و لوگوی مجاز، مالک حق انتشار، دامنهٔ آزمون و مسئول DNS/TLS/Proxy را مشخص کنید. ثبت و فعال‌سازی دامنه توسط مدیر مجاز از مسیر ADR-257 انجام می‌شود. |

[جزئیات ورودی‌های فنی و شواهد آزمون](backend-task-30-owner-input.md) · [فرایند دامنه و TLS](../adr/ADR-257-tenant-domains.md)

## FE-01-R01 · هدایت متناوب در مرورگر

مالک روی نسخهٔ `da32550ad976089a6b6b5a13dfce69eb6c3a88ce` و پایگاه آزمایشی `InsuranceClaims_Test`، با Playwright 1.61.0، Chromium 158.0.8127.108 و Node.js 26.13.0 این چهار اجرا را گزارش کرد.

| اجرا | مسیر نصب | نتیجه |
|---|---|---|
| ۱ | ریشه | PASS در عرض‌های ۱۲۸۰ و ۳۶۰ |
| ۲ | `/insuranceclaims` | PASS در عرض‌های ۱۲۸۰ و ۳۶۰ |
| ۳ | `/insuranceclaims` | FAIL در عرض ۱۲۸۰ با `page.waitForURL` و انتظار ۳۰ ثانیه‌ای تا `load`. اجرای عرض ۳۶۰ پس از شکست پردازه انجام نشد. |
| ۴ | ریشه | PASS در عرض‌های ۱۲۸۰ و ۳۶۰ |

ردپای C# به بررسی کد خروج پردازه می‌رسید. خروجی موجود مقصد و مرحلهٔ دقیق را مشخص نمی‌کند. چهار جایگاه انتظار در JavaScript عبارت‌اند از هدایت ناشناس به ورود، ورود به Home پس از OTP برای هر دو عضویت، هدایت به پیش‌نویس پس از ایجاد، و بازگشت به ورود برند پس از خروج. انتظار URL اکنون مبدأ، پیشوند و مقصد کامل را بررسی می‌کند و آمادگی با کنترل تعاملی مقصد سنجیده می‌شود. شکست با مرحلهٔ نام‌دار، viewport، مسیر نصب، URL مورد انتظار و واقعی، درخواست‌ها و طبقهٔ خطاهای کنسول در خروجی xUnit ثبت می‌شود. URLهای ناشناخته و پارامترهای فرم، هدر، OTP و متن خام کنسول در گزارش نمی‌آیند.

Locked Restore و Release Build موفق شدند. Client برابر ۱۴۹ PASS و Integration هدفمند بدون SQL برابر ۹۱ PASS بود. هر دو مجموعه صفر FAIL و SKIP داشتند. آزمون Chromium در ریشه و پیشوند با معلق نگه داشتن بارگذاری یک تصویر آزمایشی نشان داد URL و فرم ورود قبل از `load` آماده می‌شوند. این شاهد مربوط به معیار آمادگی آزمون است. علت و مرحلهٔ timeout تاریخی تا اجرای SQL-backed مالک با خروجی تازه باز می‌ماند.

برای بازآزمایی SQL، دو دستور بخش FE-01 را یک بار برای هر مسیر نصب اجرا کنید. هر دستور هر دو viewport را پوشش می‌دهد. در صورت شکست، رشتهٔ JSON موجود در پیام آزمون مرحله و مسیر را مشخص می‌کند.

## FE-01 · زیرساخت Frontend

- مبنای پیاده‌سازی `e06a0c3f0cf45906ee83ee492be6388d8e2f91bf` است. SHA محلی و پاسخ زندهٔ origin پیش از تغییر تطبیق داشتند. تصمیم مالک دربارهٔ تثبیت Backend و هشت بسته در [برنامهٔ مصوب](../../FRONTEND_COMPLETION_PLAN.md) ثبت شد.
- `App.razor` مسیر نصب را به‌عنوان base سند منتشر می‌کند. ناوبری، بازگشت ورود، لوگو و دریافت سند آن را رعایت می‌کنند. خروج دامنهٔ اختصاصی به `sign-in` همان دامنه می‌رسد. قراردادهای OpenAPI و سیاست‌های ADR-257 مبنای اتصال‌اند.
- پوستهٔ مشترک، منوی متکی به مجوز خواندن، فرم بارگذاری، صفحه‌بندی، نشان وضعیت، اعلان نتیجه و اجزای گفت‌وگو/تبِ مسیر/خط زمانی آماده‌اند. فهرست اجزای مشترک و دارایی‌ها در [Design System](../31-UI_DESIGN_SYSTEM.md) و [فهرست دارایی](../FRONTEND_ASSETS.md) ثبت شده‌اند.
- شاهد مرورگر بدون SQL برای `/` و `/insuranceclaims` در چهار اندازهٔ ۳۶۰×۸۰۰، ۳۹۰×۸۴۴، ۷۶۸×۱۰۲۴ و ۱۴۴۰×۱۰۲۴ در `artifacts/fe-01/` ثبت شد. دامنهٔ اختصاصی با DNS داخلی Chromium و دایرکتوری مصنوعی روی HTTPS آزموده شد. تصاویر ورود، RTL، استثنای LTR و فوکوس مرور شدند. پنل‌ها و فرم‌های احرازشده به اجرای مالک روی SQL نیاز دارند.
- Locked Restore و Release Build بدون هشدار یا خطا گذشتند. Client/Component برابر ۱۴۹، Architecture برابر ۴۳ و Integration هدفمند بدون SQL برابر ۲۸۳ PASS بود. هر سه مجموعه صفر FAIL و SKIP داشتند. دو اجرای مرورگر ریشه و پیشوند در شمار Integration هستند و با Playwright 1.61.0 و Chromium 158.0.8127.108 انجام شدند. اجرای SQL و سفر مرورگر احرازشده برای این تغییر با مالک باز است.
- پیش از پذیرش بخش وابستهٔ FE-02، مقصد آزمون اولیهٔ Tenant و مسئول DNS/TLS، ارائه‌دهنده و محیط آزمون OTP/CAPTCHA، و جدول Flag/کاتالوگ و دارایی مجاز برند تعیین شوند. صفحات مستقل می‌توانند روی OpenAPI فعلی شروع شوند. [ثبت وابستگی](../../FRONTEND_COMPLETION_PLAN.md#۵-قرارداد-مجوز-و-موانع-اتصال)

اجرای سفر احرازشده توسط مالک در حساب `IC_Developer`، با Playwright آمادهٔ کار و پایگاه `InsuranceClaims_Test`:

```powershell
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -Browser
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet' -Browser -BrowserMount
```

## وضعیت برنامهٔ تکمیل — 2026-12-18

- روی `dev/backend-continuation`، HEAD و SHA زندهٔ GitHub برابر `e06a0c3f0cf45906ee83ee492be6388d8e2f91bf` هستند. قراردادهای جاری در [OpenAPI](../../src/Web/InsuranceClaims.Host/wwwroot/openapi) و برنامه در [گزارش تکمیل Frontend](../../FRONTEND_COMPLETION_PLAN.md) ثبت شده‌اند.
- پذیرش Integration روی `83e56e874cdaa70b579d94ef337dc9f953c7b7d9`، **986 PASS / 0 FAIL / 1 Browser SKIP مورد انتظار**. مالک اجرای جداگانهٔ مرورگر SQL-backed را **1 PASS / 0 FAIL / 0 SKIP** گزارش کرد. همهٔ assertionها در عرض ۱۲۸۰ و ۳۶۰ با Playwright 1.61.0، Chromium 158.0.8127.108 و Node.js 26.13.0 گذشتند. SHA اجرای مرورگر جداگانه در نتیجهٔ ارسالی ذکر نشده است.
- smoke ناشناس ورود در ۳۶۰×۸۰۰، ۳۹۰×۸۴۴، ۷۶۸×۱۰۲۴ و ۱۴۴۰×۱۰۲۴ گذشت. زیر `/insuranceclaims`، `base href="/"` به درخواست ریشه‌ای فایل Blazor و ۴۰۴ منجر شد. اصلاح در FE-01 برنامه‌ریزی شد. گیت‌های کسب‌وکار، ارائه‌دهنده‌ها و پذیرش عملیاتی در گزارش و بستهٔ تسک ۳۰ بازند.

## سابقهٔ تحویل

- UI ورود/OTP، Home، CASE و فایل‌ها در feat/ui-polish از ea4f6a3 موجودند. fix محلی reset ورودی فایل در نسخه یکپارچه گزارش شد. 438 PASS، 0 FAIL، 240 SQL Skip؛ Chrome 1280/360 بخشی Host/API واقعی و بخشی mock؛ دو عضویت واقعی هنوز احراز نشده‌اند.
- Track B در Worktree جدا آغاز شده؛ وضعیت نهایی و SHA نامعلوم. کار محلی را قبل از ساخت شاخه جدید حفظ و Push کن؛ از دوباره ساختن قابلیت موجود خودداری کن. قرارداد members.json مرجع است: صفحه فهرست، جزئیات، افزودن حساب موجود، تغییر نقش و غیرفعال‌سازی، خطای 412 و کنترل دسترسی. حساب ایجادشده توسط Backend، نه ساخت حساب جعلی در UI.
- در سیستم مالک SDK 10.0.403 در `C:\Program Files\dotnet` در حساب IC_Developer قابل دسترس است. E: وجود ندارد. سه log تجمیعی exit=1 هستند؛ Codex علت را از log محلی رفع کند. تست واقعی ناموفق را PASS ثبت نکن.
- از UI و Design System فعلی استفاده کن. همه APIها هم‌مبدأ، صفحات protected بدون prerender. نقش/tenant فقط نمایش UI نیست، Backend مرجع است. مبلغ ریال دقیق و نمایش تومان، تاریخ جلالی، RTL و responsive.
- بعد از اعضا، CASE/DOC و صف اپراتور، ارزیاب/گزارش، بیمه‌گر، مالی و خاتمه. همزمان با مسئول Backend بر اساس OpenAPI قرارداد پیشنهادی صفحه را بساز؛ قبل از تحویل API واقعی یا وضعیت blocked صریح.

## گزارش جاری — 2026-12-13

- **P0-03، بررسی اولیه** در `dev/frontend@2abe412` آمادهٔ اتصال است. مسیرها `/cases/review` و `/cases/review/{caseId}` هستند. اصلاح قبلی کلید ثبت پیش‌نویس در `7d64a75` حفظ شد.
- **قرارداد** `cases.json` در `origin/develop@572a276` مبنای CR-01 تا CR-13 است. فهرست، جزئیات پایه و فهرست/دریافت پیوست API دارند. پیاده‌سازی `GET/PUT` طرفین و بیمه‌نامه‌ها (CR-02 تا CR-05) در `8e1b5cd` ادغام شد و به Migrationهای `AddCasePartiesAndPolicies` و `GrantCaseUpdateDetails` نیاز دارد. Diff قرارداد برای این چهار عملیات فقط نشان `CONTRACT_READY` را برداشته است. CR-01 و CR-06 تا CR-13 همچنان `CONTRACT_READY` هستند.
- **وابستگی** صف فعلی حداکثر بر ۱۰۰ ردیفِ بازگشتی کار می‌کند. قرارداد پارامتر جست‌وجو، صفحه‌بندی یا مسیر تاریخچهٔ کامل ندارد. عملیات بررسی به پاسخ موفق API مربوط و نقش معتبر `Broker` یا `Operator` نیاز دارند. پاسخ فعلی نشست نقش یا مجوز ندارد.
- **شواهد** Release Build موفق، ۱۴۴ Client PASS شامل ۲۶ تست جدید با پاسخ شبیه‌سازی‌شده، و کل Solution برابر ۴۷۵ PASS، صفر FAIL و ۲۴۶ SKIP است. Chrome با Host واقعی و بدون SQL هدایت هر دو مسیر به ورود را در عرض ۳۶۰ و ۱۲۸۰ تأیید کرد. E2E احرازشده به اجرای SQL با TLS معتبر و حساب `IC_Developer` وابسته است.
- **برای مسئول Backend** قرارداد جست‌وجو و صفحه‌بندی صف چگونه خواهد بود؟ نقش و مجوز هر عملیات از چه پاسخ مصوبی به Client می‌رسد؟ وضعیت‌های مجاز ایجاد درخواست مدرک و حدود نمایش موبایل/شمارهٔ بیمه‌نامه را با پیاده‌سازی تأیید کنید.
- **برش بعدی** پس از تحویل API و مجوزها، بررسی اولیه را با دو Tenant و نقش‌های Broker/Operator در SQL و مرورگر تأیید کنید. سپس صف ارزیابی P0-04 را از قرارداد مصوب آغاز کنید.

## V1-F04-UX06 — ساخت حساب، بازنشانی و رمز تازه — ۲۰۲۶-۱۲-۲۴

- `Members.razor` فرم «ساخت حساب تازه»، `MemberDetails.razor` بازنشانی با `FreshMfaForm` و `SignIn.razor` مرحلهٔ رمز تازه را دارد. اجزای تازه: `NewAccountForm` و `TemporaryPasswordPanel`. طراحی تغییر نکرده است.
- Client ‏۱۹۲ PASS. مسیر کامل ساخت، ورود اول، بازنشانی و بسته‌شدن نشست در Chrome با عرض ۱۲۸۰ و ۳۶۰ روی میزبان بازبینی اجرا شد، بدون سرریز افقی.

## بازطراحی رابط، شاخهٔ `ui/refresh` — ۲۰۲۶-۱۲-۲۵

وضعیت هر صفحه در [چک‌لیست](../UI_REFRESH_CHECKLIST.md). ترتیب: ۱، ۲، ۳، ۶، ۵، ۴.

- **فاز ۱، پوسته و حالت تاریک.** [ADR-259](../adr/ADR-259-navy-theme-dark-mode.md). تازه: `theme.js`، `ThemeSwitch`، توکن‌های `light-dark()`، `--brand-fill` و `--color-path`. قرارداد API تغییر نکرد. رنگ پیش‌فرض در `BrandColorRules` هم عوض شد، پس «بازنشانی برند» رنگ تازه می‌دهد.
- تست فاز ۱: Client ‏۱۹۴، غیر SQL ‏۷۳۲ موفق و ۱۳ رد‌شده (اختیاری)، ده آزمون مرورگر با پاسخ شبیه‌سازی‌شده و هر دو سفر مرورگر با SQL موفق. SQL روی LocalDB ‏۴۰۸ موفق و ۵ شکست محیطی `SqlEnvironmentTests` (نام حساب `IC_Developer`). اجرای رسمی روی SQL Server 2019 انجام نشده است.
- **فاز ۲، ورود.** پنل برند با `CaseRoute` و فرم کنار هم، `SignInSteps` مشترک کارکنان و ورود شخصی، جمع‌شدن حساب هنگام انتخاب سازمان، هشدار Caps Lock و صفحه‌کلید فارسی، و قاعده‌های زندهٔ رمز تازه. درخواست‌ها، ترتیب مرحله‌ها و قرارداد API تغییر نکرد. متن‌های بی‌استفاده از `UiText` حذف شدند. [تصاویر](../screenshots/ui-refresh/2-sign-in/)
- تست فاز ۲: Client ‏۲۰۰، Architecture ‏۴۳، غیر SQL ‏۷۳۲، ده آزمون مرورگر با پاسخ شبیه‌سازی‌شده و هر دو سفر مرورگر با SQL موفق. SQL روی LocalDB ‏۴۰۸ موفق و همان ۵ شکست محیطی. SQL Server 2019 اجرا نشده است.
- **فاز ۳، خانه.** ترتیب صفحه: «منتظر شما»، نمودار وضعیت پرونده‌ها، بخش‌ها، گزارش‌ها. تازه: `WaitingPanel`، `WorkCounts` و `CaseStateChart`. پیوندهای فیلترشده: `/cases?state=`، `/cases/review?readiness=`، `/reports?view=&state=` و `/insurer/claim-referrals?state=`؛ مقدار ناشناخته به سرور فرستاده نمی‌شود. نام کارگزاری در سربرگ ورود دیگر روی جاده نمی‌افتد. قرارداد API و مجوزها تغییر نکرد. خانه برای کارگزار و اپراتور یک `GET /api/cases/summary?state=Open&reviewReadiness=NotConfirmed` و برای ارزیاب یک `GET /api/assessment-offers/mine` بیشتر می‌فرستد. [تصاویر](../screenshots/ui-refresh/3-dashboard/)
- دو کمبود سمت سرور که Client راهی برایشان ندارد و به فاز ۴ سپرده شد: ۱) شمار تحویل‌های حادثهٔ منتظر تصمیم؛ خواندن صف قفل و ممیزی دارد، پس خانه فقط می‌گوید این‌ها شمرده نشده‌اند. ۲) `caseId` در ردیف گزارش‌های پرداخت، ارجاع و ارزیابی، تا کاربر از ردیف به خود پرونده برود.
- تست فاز ۳: Client ‏۲۰۸، Architecture ‏۴۳، Setup ‏۴. Integration ‏۱۱۶۰ آزمون: ۱۱۵۲ موفق، ۳ رد‌شده (اختیاری) و همان ۵ شکست محیطی `SqlEnvironmentTests` روی LocalDB. ده آزمون مرورگر با پاسخ شبیه‌سازی‌شده و هر دو سفر مرورگر با SQL در همین شمار موفق‌اند. پس از آن فقط `InsurerClaims.razor` تغییر کرد و Client و شش آزمون مرورگر خسارت، مالی و پورتال دوباره موفق شدند. SQL Server 2019 اجرا نشده است.
- **فاز ۶، بقیهٔ صفحه‌ها.** پنج commit: ۶.۱ اجزای مشترک، مدیریت و صفحهٔ یافت‌نشده؛ ۶.۲ پرونده، بررسی، مدارک و تحویل؛ ۶.۳ ارزیابی؛ ۶.۴ خسارت و مالی؛ ۶.۵ گزارش‌ها، اعلان‌ها و پنل شخصی. تازه: `SectionHead`، `Fact`، `EmptyNote`، `PageState`، `RoadEnd` و `CaseHead`. قرارداد API، مجوزها و Migration تغییر نکرد. [تصاویر](../screenshots/ui-refresh/6-pages/)
- نشانی ناشناخته: `UnknownAddress` در Host فقط به `GET` مرورگر با `Accept: text/html` و بدون پسوند فایل، پوستهٔ عمومی برنامه را با کد ۴۰۴ می‌دهد. مسیرهای `/api` (و `/b/{key}/api`)، `/health`، فایل‌ها و متدهای دیگر همان پاسخ رد پیشین را دارند و آزمون دارند.
- دادهٔ بازبینی: سناریوی S17 پیش‌نویس گزارش ذخیره‌شده دارد. فایل‌های تخصیص به نام حساب ارزیاب ثبت می‌شوند، چون فهرست او فقط فایل خودش را نشان می‌دهد. تصویرها نام شخص ندارند: ابزار، نام طرفین را پیش از نمایش جایگزین می‌کند.
- دو خطای رفع‌شده: ۱) فهرست خالی مدیریت «در دست ساخت» می‌گفت. ۲) ردیف پیوست ذخیره‌شده پس از رسیدن فهرست فایل‌ها ظاهر خود را از دست می‌داد، چون دو ردیف یک `@key` داشتند. کارکرد آن سالم بود و متن commit ‏۶.۴ که از بین رفتن handler را می‌گوید دقیق نیست.
- تست فاز ۶: Client ‏۲۱۹، Architecture ‏۴۳، Setup ‏۴ موفق. Integration ‏۱۱۷۵ آزمون: ۱۱۶۸ موفق، ۲ رد‌شدهٔ اختیاری (`BrowserTlsTests`) و همان ۵ شکست محیطی `SqlEnvironmentTests` روی LocalDB. در این شمار ده آزمون مرورگر با پاسخ شبیه‌سازی‌شده و هر دو سفر مرورگر با SQL موفق‌اند. اجرای نخست دو ایراد نشان داد: گزینشگرهای قدیمی در چهار اسکریپت، و دکمهٔ دریافت که در موبایل زیر پیام شناور می‌ماند. پس از اصلاح، فقط آزمون‌های وابسته دوباره اجرا شدند، نه کل گروه SQL. ابزار تصویربرداری ۵۳۲ نما را در روشن و تاریک سنجید: بدون سرریز افقی، کنترل بی‌نام، شناسهٔ تکراری، خطای CSP یا کنتراست کم. SQL Server 2019 اجرا نشده است.
- **فاز ۵، فرم پرونده.** `/cases/new`، پیش‌نویس، اطلاعات ثبت‌شده و اصلاح ثبت. تازه: `ChoiceCards`، `AccidentScene`، `ReadinessList`، `RegisteredFacts` و `AccidentTime`. قرارداد API، مجوزها و Migration تغییر نکرد. فهرست «لازم برای ثبت نهایی» همان شرط‌های `RegistrationGaps` در سرور را راهنمایی می‌کند و چیزی را نمی‌بندد؛ اگر آن شرط‌ها عوض شوند، `Readiness` در `CaseForm.razor` هم باید عوض شود. [تصاویر](../screenshots/ui-refresh/5-case-form/)
- تغییر رفتار فرم در فاز ۵: جای خالی خودرو در انتهای فهرست دیگر فرستاده نمی‌شود (پیش‌تر سرور کل ذخیره را رد می‌کرد) و جای خالی پیش از خودروی نوشته‌شده همان‌جا خطا می‌گیرد، تا شمارهٔ خودروی طرفین جابه‌جا نشود. پروندهٔ ثبت‌شده فرم غیرفعال ندارد و `#case-facts` را نشان می‌دهد.
- ایراد قدیمی رفع‌شده: مختصات با ممیز فارسی میان رقم لاتین نوشته می‌شد، و پس از رد ثبت نهایی تمرکز به‌جای فیلد نادرست روی پیام کلی می‌رفت.
- تست فاز ۵: Client ‏۲۲۸، Architecture ‏۴۳، Setup ‏۴ موفق. Integration ‏۱۱۷۵ آزمون: ۱۱۶۸ موفق، ۲ رد‌شدهٔ اختیاری (`BrowserTlsTests`) و همان ۵ شکست محیطی `SqlEnvironmentTests` روی LocalDB. ده آزمون مرورگر با پاسخ شبیه‌سازی‌شده و هر دو سفر مرورگر با SQL در همین شمارند. ابزار تصویربرداری ۵۶ نمای فرم را در روشن و تاریک بدون ایراد سنجید و از این پس توقف برنامه را هم گزارش می‌کند. نقشهٔ واقعی و SQL Server 2019 اجرا نشده‌اند.
- **فاز ۴، کد ورود و تعداد کل.** تازه: `ResendCode` (مشترک کارکنان و ورود شخصی)، `CodeSent` و شمار تحویل‌های حادثه در «منتظر شما». شمارش از فاصلهٔ دو زمان سرور ساخته می‌شود، پس ساعت نادرست دستگاه اثری ندارد. فهرست پرونده تعداد کل، بازهٔ ردیف و «صفحهٔ ۲ از ۴» دارد. ردیف گزارش به پرونده پیوند دارد، اگر سرور `caseId` بدهد. قراردادها در [backend.md](backend.md). [تصاویر](../screenshots/ui-refresh/4-code-and-totals/)
- ایراد رفع‌شده هنگام بازبینی تصویر: خط `@:` همراه تگ در Razor، تگ را در مرورگر خالی می‌بست و شمارهٔ پوشیده برعکس خوانده می‌شد. bUnit آن را نشان نمی‌دهد. `ui-foundation.mjs` اکنون این مرحله را در مرورگر می‌سنجد.
- تست فاز ۴: Client ‏۲۴۲، Architecture ‏۴۳، Setup ‏۴ موفق. ده آزمون مرورگر با پاسخ شبیه‌سازی‌شده و هر دو سفر مرورگر با SQL، در ریشه و زیر `/insuranceclaims`، موفق‌اند. ۷۲ نما در سه عرض و دو حالت نمایش بدون ایراد سنجیده شد. ارسال دوبارهٔ واقعی پس از ۶۰ ثانیه روی میزبان بازبینی انجام شد. نقشهٔ واقعی، پیامک واقعی و SQL Server 2019 اجرا نشده‌اند.

## پیش‌نویس ارزیاب، صفحه‌بندی مدارک و روز ایران ـ ۲۰۲۶-۱۲-۲۶

- **پیش‌نویس ارزیاب** — با ۴۱۲ یا بازخوانی، نوشتهٔ ذخیره‌نشده در فرم می‌ماند و تفاوت آن با نسخهٔ ذخیره‌شده کنارش می‌آید. تا انتخاب کاربر چیزی فرستاده نمی‌شود. کنار گذاشتن نوشته و ترک صفحه تأیید می‌خواهد. اگر تخصیص پایان یافته باشد، اطلاعات پرونده برداشته می‌شود و فقط نوشتهٔ خود ارزیاب برای رونوشت می‌ماند.
- **مدارک** — ۱۵ مورد در هر صفحه، مانند فهرست پرونده. انتخاب پیوست در گزارش ارزیاب و فرم‌های مالی همهٔ فایل‌ها را می‌خواند، نه فقط صفحهٔ جاری را.
- **خودرو** — فرم پرونده `vehicleId` هر خودرو را نگه می‌دارد و پس می‌فرستد. متن خطای `party_vehicle_missing` راه رفع را می‌گوید.
- **تاریخ** — راهنمای جست‌وجوی پرونده و گزارش‌ها، و زمان ردیف‌های گزارش روی صفحه، به وقت ایران است.
- قرارداد و نتیجهٔ آزمون‌ها در [تحویل Backend](backend.md)، بخش هم‌تاریخ. سفرهای `ui-assessment.mjs` و `ui-foundation.mjs` تعارض نسخه و صفحهٔ دوم مدارک را در چهار عرض می‌آزمایند.
