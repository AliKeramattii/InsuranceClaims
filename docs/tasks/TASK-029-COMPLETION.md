# گزارش تحویل TASK-029

**وضعیت اجرا · DELIVERED / AWAITING ARCHITECT REVIEW.** ثبت رأی‌ها، اصلاح نافذ معیار، احراز مستنداتی دو فعالیت و بسته رأی مستقل UI، اتصال‌ها و ابزار آزمون تحویل شدند. **تأیید انسانی.** مالک اجرای مستنداتی TASK-029 را مجاز کرده است. پذیرش تحویل TASK-029 و انتخاب‌های T29 به رأی مستقل نیاز دارند. [شرح Task](TASK-029.md) · [بسته و ماتریس شاهد](TASK-029-FRONTEND-UI-INTEGRATIONS-TESTING-DECISION-PACKAGE.md)

## رأی‌های ثبت‌شده و پیشرفت

| ADR | رأی یا اثر |
| --- | --- |
| ADR-198 | D1، پذیرش مستندات TASK-028 با حدود گزارش‌شده |
| ADR-199 | D2 A، سطح مشترک SQL Server 2019/150. SQL Server 2025 و Standard هدف‌های مشروط، Provider رسمی EF Core 10.x مصوب، Edition توسعه/آزمون معوق و نتیجه بررسی نصب/Edition/سطح واقعی محلی NOT VERIFIED |
| ADR-200 | D3 A، معیار مستنداتی انتخاب، قیود/حدود، تحویل/جایگزینی و قابلیت Restore با مسئول و موعد. معیار پیشین برای ردیابی در طرح حفظ شد. یکپارچه‌ساز مالک شاهد مقصد/تداخل/ادغام و عملیات/حقوق مالک ظرفیت، زیرساخت، مجوز تولید و Restore عملیاتی‌اند. توسعه‌دهنده مالک قرارداد و آزمون برنامه و مصنوعات آتی داده پروژه است. |
| ADR-201 | T28-01 A و T28-02 A، احراز Cookie/Policy/Antiforgery و PasswordHasher مستقل، Store مرجع بادوام SQL/EF با کنترل نسل و حق جاری |
| ADR-202 | T28-03 A، اجزای مشترک پلتفرم و Outbox؛ T28-04 A، primitives امنیت و Data Protection؛ T28-05 A، مشاهده‌پذیری پایه و AUD مستقل |
| ADR-203 | مجوز مستنداتی TASK-029 |
| ADR-204 | پذیرش ردیف Database و ORM پس از احراز مستنداتی چهار جزء و شرط رأی مالک. سهم ۳۰٪ داخلی برابر ۰٫۹۰ واحد درصد. |
| ADR-205 | پذیرش ردیف Backend و احراز هویت پس از احراز نسخه/سازگاری و مالکیت، مرجع نشست و نگاشت AC/AP و آزمون مقصد در معیار موجود، با تحقق شرط رأی مالک. سهم ۲۵٪ داخلی برابر ۰٫۷۵ واحد درصد. |

Phase 01 تا 03 بسته و هرکدام ۱۰۰٪، Phase 04 در جریان و **۵۵٪** است. پیشرفت پروژه **۲۶٫۶۵٪** از جمع ۲۵ و ۱٫۶۵ واحد درصد و چک‌لیست **۱۷ از ۵۰** است. ردیف‌های ۳ تا ۵ باز، Phase 05 شروع‌نشده و M7 برابر **NOT EVALUATED** است. انتخاب‌های ADR-190 و همه گیت‌های ADR-181/103، مالی، هویتی و Restore در موعد خود برقرارند. چهار قاعده مالی قبلاً تعیین شده‌اند و شاهد تخصصی تصمیم وابسته پیش از همان تصمیم و فعال‌سازی طبق رجیستری لازم است. [تصمیم‌ها](../11-DECISIONS.md#adr-198--پذیرش-task-028) · [طرح و معیارهای نافذ](PHASE-04-EXECUTION_PLAN.md) · [گیت‌ها](TASK-025-TRACEABILITY.md#رجیستری-گیتهای-الزامآور-adr-181)

## رأی‌های پیشنهادی برای مرور معمار

| کارت | توصیه و شرط مؤثر |
| --- | --- |
| T29-01 تا 03 | Radzen به‌عنوان مجموعه اصلی مشروط به شاخه، مجوز و سازگاری Interactive WASM، تقویم پلتفرم با Adapter جلالی و Picker مشروط به اثبات، و Client تایپ‌دار پلتفرم. MudBlazor و Blazor پایه و CSS بدیل UI هستند. K29-01 تا 03 جزئیات وابستگی و دسترسی را مشخص می‌کنند. |
| T29-04 تا 06 | Streaming پلتفرم و قرارداد قابل‌تعویض فایل/اسکن/کلید، XLSX با Open XML SDK و تحقیق PDF با QuestPDF. ClosedXML و PDFsharp/MigraDoc بدیل‌اند. مجوز و گراف، فارسی و فونت، IO/منابع و قرارداد مقصد در K29-04 تا 06 بررسی شوند. |
| T29-07 تا 09 | رأی قرارداد آداپتور HTTP برای OTP/اعلان، CAPTCHA با تأیید سمت سرور و مسیر نشانی دستی معتبر در قطع یا نبود نقشه. رأی هر ارائه‌دهنده به K29-07 تا 09 و شاهد قرارداد، دسترسی ایران، حداقل داده و رفتار قطع وابسته است. |
| T29-10 تا 13 | MTP در صورت سازگاری و VSTest بدیل، Playwright .NET مشروط، فیک تایپ‌دار به‌عنوان پایه و bUnit فقط برای شکاف، و SQL Server واقعی محلی پس از احراز مجاز. نسخه/Runner/باینری و entitlement در K29-10 تا 13 پیگیری می‌شوند. |

گزینه‌ها و هزینه، مجوز، امنیت، دسترسی، رفتار شکست، راه خروج و آزمون مقصد در کارت‌ها آمده‌اند. Excel/PDF قابلیت اجباری MVP و شکاف ارائه گزارش ردیف ۲/۳ است. CAPTCHA و قرارداد فایل و آزمون در ردیف ۴ ردیابی می‌شوند. پوشش یک قابلیت از وزن ردیف دیگر سهم جدا نمی‌گیرد.

## فایل‌های تغییرکرده

| گروه | فایل |
| --- | --- |
| تحویل | [TASK-029.md](TASK-029.md)، [بسته تصمیم](TASK-029-FRONTEND-UI-INTEGRATIONS-TESTING-DECISION-PACKAGE.md)، این گزارش |
| تصمیم و معیار | [ADRها](../11-DECISIONS.md)، [سؤال‌های جاری](../10-OPEN_QUESTIONS.md)، [طرح Phase 04](PHASE-04-EXECUTION_PLAN.md) |
| وضعیت و تحویل نشست | [PLAN](../../PLAN.md)، [CHECKLIST](../../CHECKLIST.md)، [PROGRESS](../../PROGRESS.md)، [CONTEXT](../../CONTEXT.md)، [HANDOFF](../../HANDOFF.md) |

## وارسی ایستا و محدودیت

- `Get-FileHash` پیش و پس از تغییرات، برابری SHA-256 هر **۲۴ سند حفاظت‌شده** را نشان داد. SHA-256 بایتی سابقه ADR، دفتر سؤال‌ها و PROGRESS با مقایسه پیشوند به اندازه نسخه قبلی برابر بود. متن قبلی CONTEXT و HANDOFF پس از کنار گذاشتن بخش درج‌شده همسان بود.
- شمار چک‌لیست با الگوی چک‌باکس در ۱۰ گروه، هر گروه ۵ ردیف، به **۵۰ فعالیت و ۱۷ تکمیل** رسید. محاسبه ۳۰ + ۲۵ و سهم فاز ۳٪، **۵۵٪ داخلی و ۲۶٫۶۵٪ کل** را تأیید کرد. شمار رجیستری مطالعه **۴۷ شناسه و ۴۶ URL یکتا** و B12=D25 احراز شد.
- وارسی **۸۳ مسیر محلی و ۲۷ سرشناسه** و یکتایی **۸ ADR، ۱۳ T29 و ۱۳ K29** و وجود شناسه‌های AC/Q/ADR با PowerShell و `rg` انجام شد. تفاوت موجودی محدود به سه سند Markdown تحویلی بود. شواهد بیرونی از گزارش معمار مورخ ۲۰۲۶-۱۲-۰۴ و مطالعه ADR-174 گرفته شدند. دسترسی شبکه، نصب، Build، تست، Prototype، اتصال SQL، تغییر زیرساخت، ایجاد فایل اجرایی و طرح فیزیکی انجام نشد. هیچ Review مستقل یا Checkpoint اجرا نشد.
- **انحراف گردش کار.** دستیار در نخستین دسته خواندن، قبل از تکمیل خواندن محدودیت‌های پیوست، یک فرمان `git status --short` اجرا کرد. دستور بعدی Git، عملیات Remote یا Checkpoint اجرا نشد. بررسی‌های گزارش از دستورات فایل‌محور به دست آمدند.

<details>
<summary>SHA-256 یکسان پیش و پس برای ۲۴ سند حفاظت‌شده</summary>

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

</details>

بسته در انتظار مرور معمار و رأی مالک محصول برای بندهای مستقل است. مجوز شروع TASK-030 و Phase 05، پذیرش ردیف‌های ۳ تا ۵، Technology Baseline و خاتمه فاز در این تحویل ثبت نشده‌اند.
