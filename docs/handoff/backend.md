# Backend handoff

## وضعیت ارزیابی فقط‌خواندنی · ۲۰۲۶-۱۲-۲۶

کد `6f67caf`. `GET /api/cases/{caseId}/assessment/status` با مجوز `Assessment.Read` و همان قاعدهٔ Tenant خواندن کامل. پاسخ فقط `status` و `turn` است، بدون محتوای گزارش، مبلغ، نام، تاریخ یا شناسه. `turn` برابر `You` فقط برای دارندهٔ مجوز اقدام بعدی است و خود فرمان همچنان وضعیت و صلاحیت را بررسی می‌کند. چون هیچ نسخهٔ گزارشی خوانده نمی‌شود، رویداد `Assessment.ReadReportHistory` ثبت نمی‌شود. خواندن کامل همچنان آن را ثبت می‌کند.

آزمون: `SqlAssessmentTests` ۲۰ موفق روی LocalDB (هر گام، پروندهٔ ناآماده و بسته، و رد بدون نشست، ارزیاب، بیمه‌گر، کارگزاری دیگر، پروندهٔ ناموجود و مجوز لغوشده)، `AuthorizationPolicyTests` ۴۰، `OpenApiContractTests` ۶ و `TenantApiGateTests` ۱۱۳ موفق.

## V1-F03 · ۲۰۲۶-۱۲-۲۱

کد `8052bc470477f12bf07aab99b9be75f7f2f04f83` روی dev/backend-continuation. دو Migration در Case و Ntf، قرارداد cases و feature-flags، درگاه‌های مستقل و رندرر محلی. Release و ۴۰۳ آزمون منتخب غیرمرورگری Integration موفق شدند. SQL و سرویس واقعی F03 و بازیابی NOT RUN هستند. [شواهد، پذیرش R01 و محدودیت‌ها](../V1_RELEASE_READINESS.md) و [اقدام مالک](../V1_F03_OWNER_CHECKLIST.md).

## V1-F02 · ۲۰۲۶-۱۲-۲۱

مالک اصلاح‌های R01 بر مبنای `831e70744c639987fb4ee65c597297a1e471cc2d` را پذیرفت. در SQL Server 2019 با IC_Developer، Claims برابر ۱۶ و Assessments برابر ۱۷، مجموع ۳۳ PASS، صفر FAIL و صفر SKIP، شامل هر چهار رگرسیون قبلی بود. لاگ مالک SHA checkout را مستقلاً چاپ نکرد. این شاهد به F02 یا کل نامزد تعمیم نمی‌یابد.

کد و آزمون `590dfedbe57c9d793401c3bb3791653cb8592263` روی `dev/backend-continuation` است. سه Migration در Case، Clm و Asm و شش سند OpenAPI تغییر کردند. قفل رابطه و پرونده، کنترل سهم و نسخه و منع اثر بدون شاهد جاری برقرارند. Release Build و ۳۵۸ آزمون هدفمند Integration گذشت. SQL واقعی و مرورگر SQL در این حساب NOT RUN هستند. [دستورها و حدود شواهد](../V1_F02.md)

[ورودی‌های تخصصی](../V1_OWNER_DECISIONS.md) بازند. کار مستقل F03 قابل شروع است. پذیرش F04 و انتشار V1 انجام نشده است.

## V1-F01-R01 · اصلاح آزمون‌های SQL · ۲۰۲۶-۱۲-۲۱

مبنای بررسی `e957011ae58971988baaa66aa2aa45d1dd7165cd` است. در این اصلاح فقط آزمون‌ها و سوابق پذیرش تغییر کردند. قرارداد عمومی، کد عملیاتی و Migration ثابت ماندند. [وضعیت اجرا](frontend.md) و [وابستگی‌های پذیرش](../V1_RELEASE_READINESS.md) را ببینید.

- **رابطه** — در `SqlOrganizationRelationshipTests.RelationshipAuthorityRequiresBothApprovalsAndBothOrganizationsActive` خط ۲۹۱، شناسه‌ها درست بودند و انتظار قبلی نام خالی داشت. صف مجاز کارگزاری نام بیمه‌گر و فهرست مقصد بیمه‌گر نام کارگزاری می‌گیرد. آزمون با دو نام متمایز برابری کامل هر دو رکورد را کنترل می‌کند. نبود تأیید دوم، کارگزاری دیگر و تعلیق هر یک از طرف‌ها نباید نام یا رابطه‌ای بدهد. آزمون آفلاین ترجمهٔ پرس‌وجو ستون نام و دو تأیید قفل‌شده را بررسی می‌کند.
- **تحویل** — در `SqlClaimReviewCycleTests.InsurerIntake_RequiresMatchingRelationshipAndASeparateDecision` خط ۵۳۶، پاک‌سازی در finally از `TwoTenants.ExecuteAsync` خط ۱۶۴ استفاده می‌کرد. مقدار بازگشتی ExecuteNonQuery مجموع ردیف‌های تمام DELETEها بود. در رد ۱۳ و در پذیرش ۱۶ ردیف گزارش شد. پذیرش یک پرونده، یک خودرو و یک سطر تاریخچه هم می‌سازد. شرط تک‌ردیفی ابزار مشترک دست‌نخورده ماند. پاک‌سازی مختص همین آزمون با شناسه‌های سازمان، عضویت، رابطه و Tenant در تراکنش انجام می‌شود و @@ROWCOUNT هر اثر را جدا می‌سنجد. انتظار دو تصمیم، یک تحویل، صفر یا یک پرونده و یک بیمه‌گر است. پیش از پاک‌سازی، مقصد، نسخه، عامل، ممیزی، رسید و تاریخچه بررسی می‌شوند.
- **ارزیابی** — خط ۶۳ در `SqlAssessmentTests.DeclineIsPrivateAndCannotBeReversedByAcceptingTheSameOffer` روی GET درخواست‌های مدرک ارزیاب دوم بود. ساخت داده با NewDraftCase نوع خسارت را خالی می‌گذاشت. خواندن این منبع علاوه بر تخصیص فعال و مالکیت، پروندهٔ باز با Financial یا Both می‌خواهد. آزمون برای دادهٔ مالی ۲۰۰ و برای نوع نامشخص و دسترسی ارزیاب دیگر ۴۰۴ می‌خواهد. انصراف یکتا، نسخه و دسترسی ارزیاب دوم، جلوگیری از پذیرش دوباره توسط منصرف، هویت دریافت‌کنندهٔ تخصیص و منع انصراف از کارگزاری دیگر هم کنترل می‌شوند.

## V1-F01 · ۲۰۲۶-۱۲-۲۱

مبنای شاخهٔ `dev/backend-continuation` برابر `e3a558865028f751b9f51510ad00e8b8706131c0` است. شناسهٔ تحویل را از commit همین بخش بخوانید. [ماتریس پذیرش](../V1_RELEASE_READINESS.md) و [اجرای آزمون](frontend.md) وضعیت جاری هستند.

- قراردادهای جدید `intakes.json` و `catalogs.json` در `src/Web/InsuranceClaims.Host/wwwroot/openapi` هستند. تغییرات همراه در assessments، cases، auth، delegations، notifications و reporting ثبت شد. تفویض مدت‌دار Intake.Submit برای InsuranceClaimsOperator، Intake.Decide برای Broker و Catalog.Select برای BrokerageAdmin مستقل است. انتشار مرکزی با MFA تازه مقید به عملیات و ETag روی دامنهٔ سراسری انجام می‌شود.
- ثبت شخصی به IPersonalRegistrationEvidence مستقل نیاز دارد. پیاده‌سازی واقعی تأییدکننده در Host وجود ندارد. ارسال و ثبت با کلید تکرار، تصمیم تحویل با If-Match، تراکنش و ممیزی انجام می‌شوند. پذیرش در رابطهٔ فعلی نسخهٔ پیشنهاد را کنترل می‌کند. رسید دسترسی خودکار به پرونده نمی‌دهد.
- مهاجرت‌های `AddCatalogHistory`، `AddCaseIntake`، `AddOfferDeclines` و `LinkAssignmentRequests` به ترتیب وابستگی Host اعمال می‌شوند. تاریخچهٔ فهرست، اصل و تصمیم تحویل، انصراف و پیوند درخواست به تخصیص ذخیره می‌شوند. مدل، اسکریپت آفلاین، قراردادها و مجوزها در اجرای Integration با ۶۶۸ PASS، صفر FAIL و ۳۶۶ SKIP بررسی شدند. اعمال، برگشت و کنترل FK روی SQL واقعی باز هستند. اجرای واقعی فقط بر Dev/Test مستقل.
- مصرف اعلان در تراکنش Outbox با `Outbox:DispatchEnabled` و بررسی دوبارهٔ مجوز انجام می‌شود. هیچ ارائه‌دهندهٔ واقعی فعال نشد. `withinExportLimits` با تعداد همهٔ ردیف‌های مجاز و دو مرز تاریخ UTC سنجیده می‌شود. صدور فایل همچنان غیرفعال است.

## نقطه شروع (از گزارش‌های در دسترس)
- زیرساخت IAM/ORG/CASE/DOC/AUD موجود است؛ Git واقعی مقدم بر ZIP. طبق START-HERE در ZIP، API اعضا و CSP به phase-06-backend رسیده‌اند (`b73cd91`)، در فایل HANDOFF قدیمی‌تر هنوز feat/backend-members بدون commit توصیف شده بود. مسئول Backend آخرین SHA و کار جدید خود را اعلام کند.
- قرارداد `src/Web/InsuranceClaims.Host/wwwroot/openapi/members.json`: GET list/detail، POST افزودن حساب موجود، PUT roles، POST deactivate. نقش Broker/Operator/Assessor؛ ادمین از این مسیر تغییر نمی‌کند. CSRF، Idempotency-Key، ETag/If-Match، 412. ساخت حساب واقعی/دعوت، reactivation و تفویض مدیر هنوز نیازمند احراز/تصمیم مرتبط. فرمان‌های Dev ایجاد حساب و Grant موجودند.
- ZIP کد UI ea4f6a3 + اسناد مقصد است، نه Merge. 438 non-SQL PASS، 240 SQL Skip در اجرای بعدی Codex؛ اجرای تجمیعی مالک سه exit=1. علت دقیق معلوم نیست. تست SQL 516/516 مربوط به اجرای قبلی اعضاست، نه این نسخه.
- سقف 10 خودرو در رابط/API/EF گزارش شده؛ سقف V1 دو خودرو و دو راننده. Backend و قرارداد و validation همه مسیرهای ثبت/ویرایش/submit و پیش‌نویس‌های قدیمی را اصلاح کند؛ مدل توسعه‌پذیر و عدم حذف داده حفظ شود.
- ASM/CLM در ZIP اسکلت بودند؛ قبل از ساخت، GitHub تازه را بررسی کن. کار بعدی: P0-02/03/04/05/06 به ترتیب، API First؛ قرارداد هر قابلیت را از کد و قواعد PRD و state machines استخراج و Push کن. P1 نیز در صورت فرصت و ثبت ناتمام‌ها.

## قراردادهای آماده (۲۰۲۶-۱۲-۱۲) — برای مسیر Frontend
موارد `API_READY` پیاده شده‌اند؛ بقیه هنوز پاسخ واقعی ندارند. نقش، DTO، کدهای خطا و مثال ساختگی هر مورد در `src/Web/InsuranceClaims.Host/wwwroot/openapi/cases.json` است (`x-status`, `x-roles`, `x-permission`).

| ID | مسیر | OpenAPI | وضعیت | نکته برای Frontend |
|---|---|---|---|---|
| CR-01 | `GET /api/cases?state=&reviewReadiness=` | cases.json | API_READY | فیلتر state و reviewReadiness اعمال می‌شود؛ مقدار ناشناخته 400. سقف همان ۱۰۰. |
| CR-02 | `GET /api/cases/{caseId}/parties` | cases.json | API_READY | ETag همان ETag پرونده است. Broker، Operator. |
| CR-03 | `PUT /api/cases/{caseId}/parties` | cases.json | API_READY | کل فهرست جایگزین می‌شود؛ partyId موجود را پس بفرست. پس از موفقیت ETag پرونده عوض می‌شود. |
| CR-04 | `GET /api/cases/{caseId}/insurance-policies` | cases.json | API_READY | حداکثر ۴ جایگاه (طرف × پوشش). |
| CR-05 | `PUT /api/cases/{caseId}/insurance-policies` | cases.json | API_READY | همه فیلدها جز side و coverage اختیاری. If-Match پرونده. |
| CR-06 | `GET /api/cases/{caseId}/duplicate-candidates` | cases.json | API_READY | فقط سرنخ: موبایل یکسان، یا (زمان تا ۲۴ ساعت اختلاف و مدل خودرو یکسان). |
| CR-07 | `POST /api/cases/{caseId}/duplicate` | cases.json | API_READY | فقط Broker. Open → Duplicate (مقدار موجود). |
| CR-08 | `GET /api/cases/{caseId}/review` | cases.json | API_READY | تا پیش از تأیید NotConfirmed و بعد از آن Ready. |
| CR-09 | `POST /api/cases/{caseId}/review/confirm` | cases.json | API_READY | فقط Operator. بدون یادداشت، {} بفرست. |
| CR-10 | `GET /api/cases/{caseId}/document-requests` | cases.json | API_READY | Broker، Operator. |
| CR-11 | `POST /api/cases/{caseId}/document-requests` | cases.json | API_READY | Idempotency-Key. پیامی برای کسی ارسال نمی‌شود. |
| CR-12 | `GET /api/cases/{caseId}/document-requests/{requestId}` | cases.json | API_READY | ETag خود درخواست. |
| CR-13 | `POST /api/cases/{caseId}/document-requests/{requestId}/cancel` | cases.json | API_READY | If-Match درخواست، نه پرونده. دلیل لازم است. |

- فیلدهای اختیاری تازه در `Case`: `reviewReadiness` و `duplicateOfCaseId` (در پاسخ فهرست، خواندن و ثبت تکراری برگردانده می‌شوند). هیچ ورودی اجباری به درخواست‌های قبلی و مقدار تازه‌ای به `state` اضافه نشده.
- کدهای تازه: `case_not_editable`، `case_not_open`، `duplicate_target_unavailable`، `review_already_confirmed`، `document_request_not_open`.

### برش ۱: طرفین و بیمه‌نامه (CR-02 تا CR-05)
- تست غیر SQL: کل ۷۴۴، موفق ۴۸۵، ناموفق ۰، رد‌شده ۲۵۹. Build نسخه Release بدون هشدار؛ restore قفل‌شده موفق.
- **تست SQL: NOT RUN.** ۱۳ مورد تازه در `SqlCasePartiesTests` و Migrationها هنوز روی SQL Server اجرا نشده‌اند.
- Migration: `AddCasePartiesAndPolicies` (سه جدول تازه) و `GrantCaseUpdateDetails` (فقط داده: نقش‌هایی که `Case.UpdateDraft` دارند `Case.UpdateDetails` می‌گیرند). قبل از استفاده، `migrate-database` لازم است.
- Migration داده‌ی `GrantCaseUpdateDetails` که `Case.UpdateDetails` را می‌دهد **هیچ رکورد ممیزی نمی‌نویسد**.
- `Case.UpdateDetails` مثل `Case.UpdateDraft` ورود دوعاملی نمی‌خواهد.
- برای Frontend: هر خودرو `vehicleId` پایدار دارد. با جابه‌جایی خودرو، `vehiclePosition` طرف‌های وصل به آن در همان تراکنش جابه‌جا می‌شود. حذف خودرویی که طرفی به آن وصل است با `party_vehicle_missing` رد می‌شود (از ۲۰۲۶-۱۲-۲۶).

### برش ۲، بخش اول: CR-01، CR-06، CR-08
- تست غیر SQL: کل ۷۶۳، موفق ۴۹۷، ناموفق ۰، رد‌شده ۲۶۶. Build نسخه Release بدون هشدار.
- **تست SQL: NOT RUN** (۷ مورد تازه در `SqlCaseReviewTests`).
- Migration: `AddCaseReview` (فقط جدول تازه).

### برش ۲، بخش دوم: CR-07، CR-09 تا CR-13
- تست غیر SQL: کل ۷۹۹، موفق ۵۲۳، ناموفق ۰، رد‌شده ۲۷۶. Build نسخه Release بدون هشدار؛ restore قفل‌شده موفق.
- **تست SQL: NOT RUN** (۱۰ مورد تازه در `SqlReviewCommandTests`، شامل لغو Q-023).
- Migration: `AddCaseDuplicate`، `AddDocumentRequests` (جدول‌های تازه) و `GrantCaseReviewPermissions` (فقط داده). قبل از استفاده، `migrate-database` لازم است.
- مجوزها: `Case.ConfirmReview` (Operator)، `Case.ResolveDuplicate` (Broker)، `DocumentRequest.Read` و `DocumentRequest.Manage` (Broker و Operator). هیچ‌کدام ورود دوعاملی نمی‌خواهد.
- Migration داده‌ی `GrantCaseReviewPermissions` (دادن مجوز به نقش‌های موجود) **هیچ رکورد ممیزی نمی‌نویسد**؛ هر عملی که با این مجوزها انجام شود ممیزی می‌شود.
- تأیید آمادگی نقش Operator می‌خواهد؛ مدیر اول فقط نقش Broker دارد.
- پنج کلید خارجی بین‌ماژولی تازه تأیید و در `ExpectedSchema` ثبت شد: `Case_CaseReview(ConfirmedByAccountId)`، `Case_CaseDuplicate(DecidedByAccountId)`، `Doc_DocumentRequest(CreatedByAccountId)` و `(CancelledByAccountId)` به `Iam_Account`، و `Doc_DocumentRequest(OwnerTenantId,CaseId)` به `Case_CaseRecord`.

## برش ۳ و ۴: ارزیابی (API_READY) — برای مسیر Frontend
قرارداد و مثال‌های ساختگی: `src/Web/InsuranceClaims.Host/wwwroot/openapi/assessments.json`.

| مسیر | چه کسی |
|---|---|
| `POST /api/cases/{caseId}/assessment-offers` | Broker، Operator |
| `POST /api/assessment-offers/{offerId}/revoke` | Broker، Operator |
| `GET /api/cases/{caseId}/assessment` | Broker، Operator |
| `GET /api/assessment-offers/mine` و `POST .../{offerId}/accept` | Assessor |
| `GET /api/assignments/mine` | Assessor |
| `POST /api/assignments/{assignmentId}/revoke` | Broker |
| `GET`/`PUT /api/assignments/{assignmentId}/report` و `POST .../submit` | Assessor صاحب تخصیص |
| `POST .../report/versions/{v}/approve` و `.../request-correction` | Broker |
| `GET`/`POST /api/assignments/{assignmentId}/attachments` و `GET .../{attachmentId}/content` | Assessor صاحب تخصیص |

- عرضه فقط برای پرونده Open با آمادگی تأییدشده؛ به همه ارزیاب‌های فعال همان کارگزاری؛ مهلت ۲۴ ساعت. اولین پذیرش برنده است و بعدی 409 می‌گیرد.
- هر پرونده یک عرضه باز و یک تخصیص فعال دارد. ارسال گزارش تخصیص را پایان می‌دهد و ارزیاب دیگر پرونده و فایل‌ها را نمی‌بیند؛ درخواست اصلاح همان تخصیص را دوباره فعال می‌کند.
- ETag تخصیص، گزارش را هم پوشش می‌دهد (`version` در بدنه؛ در `If-Match` داخل گیومه). `Idempotency-Key` برای ساخت و پذیرش عرضه.
- کدهای تازه: `review_not_confirmed`، `offer_already_open`، `offer_not_open`، `offer_expired`، `assignment_active`، `assignment_not_active`، `assessment_already_exists`، `report_not_draft`، `report_incomplete`، `report_version_not_submitted`، `attachment_not_available`.
- ساخته نشده: ارزیابی مجدد (FR-016)، اعلان انقضا یا نبود ارزیاب (Q-053)، شروع/انتظار/ادامه ارزیابی و درخواست مدرک توسط ارزیاب، لغو کل نوبت (ADR-061)، تنظیم مهلت. هیچ اثر مالی یا پرداختی ندارد.
- مجوزها: `AssessmentOffer.Manage` و `Assessment.Read` (Broker، Operator)، `Assignment.Revoke` و `Report.Review` (Broker)، `AssessmentOffer.Respond` و `Assignment.Work` (Assessor). ورود دوعاملی نمی‌خواهند.
- Migration: `InitialAsmSchema` (چهار جدول تازه `Asm_`) و `GrantAssessmentPermissions` (فقط داده؛ **رکورد ممیزی نمی‌نویسد**). قبل از استفاده، `migrate-database` لازم است.
- کلیدهای خارجی تازه در `ExpectedSchema`: `Asm_AssessmentOffer(OwnerTenantId,CaseId)` به `Case_CaseRecord`؛ و به `Iam_Account`: `Asm_AssessmentOffer(CreatedByAccountId, RevokedByAccountId)`، `Asm_Assignment(AcceptedByAccountId, RevokedByAccountId)`، `Asm_ReportVersion(SubmittedByAccountId, ReviewedByAccountId)`.
- تست غیر SQL: کل ۸۵۱، موفق ۵۶۷، ناموفق ۰، رد‌شده ۲۸۴. Build نسخه Release بدون هشدار؛ restore قفل‌شده موفق.
- **تست SQL: NOT RUN** (۸ مورد تازه در `SqlAssessmentTests`).

### Assumptions pending Q-063
1. گزارش فقط این‌هاست: برآورد مالی به ریال (عدد صحیح، ۰ تا ۱۰^۱۵)، یادداشت متنی (حداکثر ۴۰۰۰ نویسه)، حداکثر ۲۰ پیوست، شماره نسخه و وضعیت Draft/Submitted/Approved/CorrectionRequested.
2. برای ارسال، فقط مبلغ برآورد الزامی است؛ یادداشت و پیوست اختیاری‌اند.
3. پیوست از همان سازوکار فایل پرونده است (PDF/JPEG/PNG، ۱۰ مگابایت، اسکن)، بدون دسته‌بندی. ارزیاب فقط فایل‌های بارگذاری‌شده خودش را می‌بیند و ارجاع می‌دهد.
4. برآورد جانی هیچ فیلدی ندارد و بسته می‌ماند، حتی در پرونده جانی.
5. نمای عرضه: نوع حادثه، نوع خسارت، مدل خودرو و زمان‌ها. «محدوده کلی حادثه» و «شماره مرجع» (BR-051) هنوز داده‌ای ندارند.
6. ارزیاب تخصیص‌دار علاوه بر آن، زمان و نشانی دستی حادثه را می‌بیند؛ نام و موبایل طرف‌ها را نمی‌بیند.
7. واجد شرایط یعنی عضو فعال با نقش Assessor؛ صلاحیت تخصصی و تعارض نقش (Q-044) کنترل نمی‌شود.

### فرض‌های قرارداد که هنوز تأیید نشده‌اند
1. داده شخصی طرف فقط نام و موبایل (هر دو اختیاری)؛ کد ملی، گواهینامه و اطلاعات پزشکی گرفته نمی‌شود.
2. پوشاندن موبایل و شماره بیمه‌نامه (ADR-016): فعلاً Broker و Operator مقدار کامل می‌بینند.
3. `insurerName` متن آزاد است؛ فهرست بیمه‌گرها هنوز وجود ندارد.
4. معیار سرنخ تکراری (Q-013): موبایل، زمان حادثه، مدل خودرو. اصلاح تشخیص تکراری در این قرارداد نیست.
5. درخواست مدرک باز، مانع تأیید آمادگی نیست. تغییر بعدی داده، آمادگی را لغو نمی‌کند. لغو آمادگی مسیر ندارد.
6. لغو درخواست مدرک برای Broker و Operator (Q-023)؛ پاسخ و پذیرش مدرک و دسترسی طرف پرونده بعداً.

## گزارش جاری — ۲۰۲۶-۱۲-۱۳
- `work/v1-backend-completion` روی `d1483b9` با تغییرات برش در درخت کاری. ادغام `origin/develop@4102ae1` در `e39c980` و حفظ بررسی اولیه در `d7e3b8a`.
- `cases.json` اختیار جاری عملیات بررسی، تاریخچهٔ پرونده و خطای `party_vehicle_missing` را ثبت می‌کند. `assessments.json` عرضهٔ گروهی ارزیابی مجدد مالی از نسخهٔ تأییدشده و `claims.json` ساخت، فهرست، جزئیات و ویرایش پیش‌نویس کارگزار را پوشش می‌دهند.
- Migrationهای تازه `LinkFinancialReassessmentToReport`، `InitialClmSchema`، `GrantReassessmentPermission` و `GrantClaimDraftPermissions`. اسکریپت‌های SQL تولید و بررسی شدند. `Outbox:DispatchEnabled` فقط با ناشر پیکربندی‌شده پردازش دوره‌ای را آغاز می‌کند.
- Locked Restore، Release Build و Publish موفق. تست‌های Release با ۶۰۸ PASS، صفر FAIL و ۲۸۸ SKIP. اتصال خواندنی TLS و Windows به SQL Server 2019 در Dev/Test با نشست مالک برقرار است. Dev بدون جدول و Test فاقد Migrationهای جدید است. اعمال Migration، SQL Integration و مرورگر احرازشده در انتظار حساب محدود `IC_Developer` هستند.
- ارجاع و پاسخ بیمه‌گر وابسته به رابطه و تفویض معتبر و مرجع قلم خسارت‌اند. اثر مالی، اعتراض و خاتمه، گردش‌های IAM/ORG و خدمات عملیاتی هنوز تحویل نشده‌اند.

## تثبیت Backend — ۲۰۲۶-۱۲-۱۳

- مبنا `df278b7` در `work/v1-backend-completion`. قراردادهای `branding.json`، تاریخچه و لغو پیش‌نویس در `claims.json`، اصلاح ثبت در `cases.json` و تخصیص مستقیم مالی در `assessments.json` با مسیرها و کنترل نسخه هماهنگ‌اند. مجوز `ClaimDraft.Cancel` تا احراز شاهد مصوب تخصیص ندارد.
- Locked Restore و Release Build موفق‌اند. منبع ممیزی NuGet در دسترس نبود. Architecture، Integration، Client و Setup در Release مجموعاً ۶۱۳ PASS، صفر FAIL و ۲۹۶ SKIP. Migrationهای تازه `AddClaimDraftCancellation` و `InitialCfgSchema`. برگشت Migration لغو، در حضور درخواست لغوشده متوقف می‌شود تا سابقه حفظ شود.
- اجرای واقعی Migration، Integration SQL و مرورگر در حساب `IC_Developer` باقی است. از ریشهٔ پروژه در PowerShell تعاملی همان حساب، ابتدا Release را Build کنید. برای Dev، مقصد را صریح با `$env:ConnectionStrings__InsuranceClaims = 'Data Source=lpc:localhost\SQLSERVER2019;Initial Catalog=InsuranceClaims_Dev;Integrated Security=True;Encrypt=True;TrustServerCertificate=False'` تعیین کنید و `dotnet .\src\Web\InsuranceClaims.Host\bin\Release\net10.0\InsuranceClaims.Host.dll migrate-database --environment Development` را اجرا کنید. در Prompt نام `InsuranceClaims_Dev` را تأیید و سپس متغیر همان نشست را حذف کنید.
- روی DB Test اختصاصی و به‌ترتیب، `.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet'` و سپس همان فرمان با `-Browser` اجرا شوند. مسیر Test خودش Migration را اعمال می‌کند.

## گردش پیشرفت ارزیابی

- پس از checkpoint تثبیت `adcb6dc`، قرارداد `PUT /api/assignments/{assignmentId}/progress` در `assessments.json` شروع، انتظار مدرک و ادامه را با If-Match برای ارزیاب صاحب تخصیص پوشش می‌دهد. توقف و ادامه دلیل می‌خواهند و ارسال گزارش در حالت انتظار رد می‌شود. دلایل در سابقه ASM و خود گذار در Audit و Outbox ثبت می‌شوند.
- Migration `AddAssignmentProgress` وضعیت تخصیص و جدول تاریخچه را اضافه می‌کند و پیشرفت تخصیص‌های دارای گزارش قدیمی را از همان گزارش تشخیص می‌دهد. اسکریپت رفت و برگشت تولید شد. Release با ۶۱۵ PASS، صفر FAIL و ۲۹۷ SKIP. اجرای SQL و Browser همچنان در انتظار `IC_Developer` است.

## مقصد پیشنهادی CLM

- پس از `6dc17c1`، قرارداد `GET/PUT /api/cases/{caseId}/claims/{requestId}/referral-destination` در `claims.json` است. فقط سازمان بیمه با رابطهٔ فعال دوسویهٔ همان کارگزاری قابل انتخاب است. PUT مجوز Draft.Manage و If-Match/CSRF می‌خواهد و ETag تازه برمی‌گرداند. انتخاب با شناسهٔ ORG ثبت می‌شود و متن آزاد نام بیمه‌گر مرجع انتخاب نیست.
- Migration `AddClaimReferralDestination` با FK واقعی به `Org_Organization`. اسکریپت رفت و برگشت تولید شد. Release با ۶۱۹ PASS، صفر FAIL و ۲۹۷ SKIP. اتصال واقعی همچنان نیازمند نتیجهٔ فرمان‌های SQL بالاست.
- ارسال واقعی و پاسخ بیمه‌گر به شاهد اعتبار پوشش Q-028، قلم واجد، مرجع نسخه‌ای مدارک و تفویض همان بیمه‌گر نیاز دارند. لغو CLM تا شاهد لازم و آثار مالی وابسته تا احراز Q-016/017/024/051 بسته‌اند.

## تعیین تکلیف نوبت ASM

- پس از `d688a38`، `POST /api/cases/{caseId}/assessment-rounds/{offerId}/resolve` در `assessments.json` لغو یا خاتمه با دلیل، If-Match و CSRF را برای Broker دارای `Assessment.Resolve` ثبت می‌کند. نسخه ارسالی گزارش و درخواست‌های مدرک حفظ می‌شوند. نوبت تأییدشده رد می‌شود.
- Migrationهای `AddAssessmentRoundResolution` و `GrantAssessmentRoundResolution`. Release با ۶۱۹ PASS، صفر FAIL و ۲۹۸ SKIP. تست رقابت نسخه و جداسازی Tenant برای این برش به اجرای SQL نیاز دارد. نقش سراسری و قواعد تخصصی Q-063 بازند.

## مدل مالی و مانده

- پس از `b1bd510`، `GET .../claims/{requestId}/financial-summary` در `claims.json` مبلغ مصوب، جمع یک‌بارهٔ نسخهٔ جاری پرداخت معتبر، مانده، کسری و مازاد را با ریال دقیق برمی‌گرداند. مبلغ مصوب نامعین از صفر جداست. خواندن به `ClaimFinance.Read`، نشست MFA و ثبت ممیزی نیاز دارد. این مجوز هنوز به نقش پیش‌فرض اعطا نشده است.
- `AddClaimFinancialVersions` نسخهٔ تصویب، شناسهٔ پرداخت، نسخهٔ پرداخت و مرجع رسید را اضافه می‌کند. مسیرهای ایجاد اثر مالی، تخصیص تخصصی و تغییر/ابطال همچنان تابع Q-016/017/024/051 هستند. Release با ۶۲۴ PASS، صفر FAIL و ۲۹۹ SKIP. تست جمع نسخه‌های رقابتی و دسترسی MFA به SQL واقعی نیاز دارد.

## فهرست پرداخت و گزارش مغایرت

- پس از `d142f79`، `GET .../payments` نسخه‌های جاری را با `ClaimFinance.Read` می‌خواند. `POST .../payments/{paymentId}/discrepancies` افزون بر آن `PaymentDiscrepancy.Report`، MFA و Idempotency-Key می‌خواهد و گزارش را به همان نسخهٔ جاری مقید می‌کند. گزارش فقط سابقه، ممیزی و Outbox می‌سازد و بر جمع معتبر اثر ندارد. این مجوزها هنوز به نقش پیش‌فرض اعطا نشده‌اند.
- Migration `AddClaimPaymentDiscrepancies`. Release با ۶۲۴ PASS، صفر FAIL و ۲۹۹ SKIP. تکرار فرمان و ثبات مانده پس از گزارش در تست SQL پوشش داده شده‌اند و اجرای واقعی در انتظار `IC_Developer` است.

## پیش‌شرط ارجاع و بازگشایی

- پس از `01aa28f`، `GET .../claims/{requestId}/submission-readiness` وابستگی‌های پیش‌نویس به نوع خسارت، گزارش مصوب، طرف پرونده و رابطهٔ جاری بیمه‌گر را می‌سنجد. شاهد پوشش Q-028، قلم واجد و گزارش تخصصی جانی Q-063 همچنان گیت دارند.
- `POST /api/cases/{caseId}/reopen` با `Case.Reopen`، If-Match، CSRF و شاهد تازهٔ MFA مخصوص اقدام، فقط Closed را به Open برمی‌گرداند. دلیل، سابقهٔ خاتمه و دادهٔ درخواست‌ها و پرداخت‌ها حفظ می‌شوند. نبود سرویس واقعی `IFreshMfaEvidence` موجب 403 است. مجوز به نقش پیش‌فرض اعطا نشده است.
- Migration `AddCaseReopenHistory`. Release با ۶۲۴ PASS، صفر FAIL و ۳۰۰ SKIP. تست SQL مسیر بازگشایی از fixture احراز استفاده می‌کند و هنوز اجرا نشده است.

## موانع خاتمه و اقلام ضروری

- پس از `f026b23`، `GET /api/cases/{caseId}/closure-readiness` با `Case.Read+ClaimFinance.Read` موانع جاری ASM/DOC/CLM، مانده و مغایرت را با ممیزی خواندن گزارش می‌کند. احراز اعتراض و شاهد تصمیم خاتمه همچنان لازم‌اند. این API اثر خاتمه ایجاد نمی‌کند.
- Migration `AddDocumentRequirementFlag` فیلد اختیاری `isRequired` را اضافه می‌کند. مقدار قدیمی یا نامعین تا تعیین تکلیف، محافظه‌کارانه مانع خاتمه است. قرارداد قبلی و replay درخواست‌های بدون این فیلد معتبرند. ساخت درخواست مدرک در تراکنش، وضعیت پرونده را زیر قفل دوباره می‌سنجد.
- Release با ۶۲۴ PASS، صفر FAIL و ۳۰۱ SKIP. اجرای SQL و Browser همچنان در انتظار `IC_Developer` است.

## جست‌وجو و نمای شمارشی پرونده

- پس از `7625374`، `GET /api/cases` و `GET /api/cases/summary` فیلترهای یکسانِ شناسهٔ دقیق پرونده، وضعیت، آمادگی بررسی و بازهٔ تاریخ ایجاد به UTC را می‌پذیرند. فیلترها پیش از صفحه‌بندی یا شمارش اعمال می‌شوند. Release با ۶۲۹ PASS، صفر FAIL و ۳۰۱ SKIP. Migration تازه‌ای برای این برش وجود ندارد.

## صف بیمه‌گر

- پس از `9d4c206`، `GET /api/insurer/claim-referrals` و جزئیات همان ارجاع در `insurer-claims.json` با `ClaimReferral.Read` و ممیزی خواندن ارائه شده‌اند. فقط سازمان مقصد و همان ترکیب کارگزاری، رابطه و نسخهٔ تأیید فعال پذیرفته می‌شود. DTO به شناسهٔ ارجاع، شمارهٔ نسخه و زمان ارسال محدود است. مجوز به نقش پیش‌فرض اعطا نشده است.
- `AddInsurerClaimReferrals` مرجع نسخهٔ درخواست، بیمه‌گر، رابطه و نسخهٔ مدرک پوشش را ذخیره می‌کند. مسیر ایجاد ارجاع و پاسخ عملیاتی بیمه‌گر هنوز به گیت‌های Q-028، قلم واجد و تفویض معتبر وابسته است. Release با ۶۳۰ PASS، صفر FAIL و ۳۰۱ SKIP. آزمون SQL واقعی در انتظار اجراست.

## اقلام پیشنهادی پیش‌نویس

- پس از `89382e9`، `GET/PUT .../claims/{requestId}/items` اقلام پیشنهادی همان پیش‌نویس را می‌خواند و جایگزین می‌کند. هویت قلم موجود، ترتیب و انتساب اختیاری به طرف همان پرونده حفظ می‌شود. PUT با If-Match/CSRF، ممیزی و Outbox همراه است. آمادگی ارجاع نبود قلم و حذف طرف منتسب را مشخص می‌کند و گیت واجدبودن قلم برقرار است.
- Migration `AddClaimDraftItems`. Locked Restore و Release Build موفق‌اند. ۶۳۰ PASS، صفر FAIL، ۳۰۱ SKIP. ممیزی NuGet همچنان به منبع دسترسی ندارد و مسیر SQL تغییر اقلام اجرا نشده است.

## تاریخچهٔ ارزیابی و پرداخت

- پس از `99ce676`، تاریخچهٔ تغییر پیشرفت تخصیص در `assessments.json` و تاریخچهٔ نسخه‌های پرداخت در `claims.json` با قید دامنه و ممیزی خواندن در دسترس‌اند. EF ویرایش یا حذف نسخه‌های ثبت‌شدهٔ مالی و ارجاع را از مسیر عادی برنامه رد می‌کند.
- Release Build موفق و ۶۳۲ PASS، صفر FAIL، ۳۰۱ SKIP. Migration تازه‌ای برای این برش وجود ندارد. اسکریپت‌های رفت‌وبرگشت Migrationهای این نوبت تولید شدند و روی SQL Server اجرا نشده‌اند.

## گیت لغو و آزمون دامنهٔ بیمه‌گر

- پس از `a3bd136`، لغو پیش‌نویس افزون بر مجوز مستقل، مرجع مصوب اعتبارسنجی شاهد همان نسخه و موانع حل‌نشده را در تراکنش می‌خواهد. تا زمان تأمین آن، حتی اعطای مجوز `ClaimDraft.Cancel` با 403 مواجه می‌شود. هیچ ارائه‌دهندهٔ جایگزین در برنامه ثبت نشده است.
- تست SQL دسترسی بیمه‌گر، ارجاع کارگزاری دیگر با شناسه‌های مشابه رابطه را نیز پوشش می‌دهد. اجرای واقعی SQL و مرورگر در حساب `IC_Developer` باقی است. این برش Migration ندارد.

## گردش ارجاع، پاسخ، اعتراض و خاتمه

- پس از `caa7e6c`، ثبت نهایی CLM، آغاز بررسی و پنج پاسخ بیمه‌گر با If-Match، نسخهٔ ارجاع، ممیزی و Outbox پیاده شدند. `IClaimReferralEvidence` باید پوشش، اقلام، گیرنده و مدارک همان نسخه را اثبات کند. تولیدکنندهٔ مصوب Q-028 موجود نیست. ثبت داخلی اعتراض نسبت به نسخهٔ دقیق پاسخ با دلیل و مرجع اختیاری مدرک، تا تعیین اعتبار مانع خاتمه است. بررسی تخصصی Q-018 باز است.
- `POST /api/cases/{caseId}/close` موانع ASM/DOC/CLM را در تراکنش بررسی و فقط با شاهد مصوب خاتمه و احراز تازه، Closed و سابقه را ثبت می‌کند. مسیرهای بستن و بازگشایی از `POST /api/auth/fresh-action`، کوکی امن و `X-Fresh-MFA-Code` استفاده می‌کنند. کد به نشست، عضویت، پرونده، عمل و If-Match مقید و یک‌بارمصرف است. تحویل واقعی نیازمند SMS/CAPTCHA پیکربندی‌شده است. مجوزهای حساس جدید به نقش پیش‌فرض اعطا نشده‌اند.
- Migrationهای `AddClaimReviewWorkflow` و `AddClaimObjections`. اسکریپت رفت‌وبرگشت تولید شد. Locked Restore و Release Build موفق، ۶۴۷ PASS، صفر FAIL، ۳۰۳ SKIP. منبع ممیزی NuGet در دسترس نبود. SQL واقعی و مرورگر در انتظار `IC_Developer` هستند.

## اصلاح و ارسال مجدد CLM

- پس از `237e2cb`، `POST .../revise` با If-Match برای اصلاح، رد قابل اصلاح و درخواست ارزیابی مجدد نسخهٔ تازه می‌سازد. مقصد ثابت است و پاسخ و اقلام نسخهٔ قبلی حفظ می‌شوند. در ارزیابی مجدد، ارسال به گزارش تأییدشدهٔ مرتبط با گزارش قبلی و همان گیت پوشش وابسته است. کارگزار جزئیات پاسخ نسخه‌ای را از `GET .../responses/{version}` می‌خواند.
- Migration `AddClaimRevisions`. Release با ۶۴۷ PASS، صفر FAIL و ۳۰۴ SKIP. آزمون واقعی بررسی، اعتراض و اصلاح روی SQL هنوز اجرا نشده است.

## ثبت گزارش پرداخت بیرونی

- پس از `68386dd`، `POST .../payments/unverified` با مجوز مستقل، احراز تازه، If-Match، Idempotency-Key و رسید قابل‌دسترسی، پرداخت ادعایی بیمه‌گر مقصد را به‌عنوان مغایرت ثبت می‌کند. گزارش در تراکنش با ممیزی و Outbox ذخیره می‌شود و جمع پرداخت معتبر را تغییر نمی‌دهد. یکتایی تجاری رسید Q-024 و اعتبار اثر مالی هنوز نیازمند شاهدند.
- Release با ۶۵۲ PASS، صفر FAIL و ۳۰۴ SKIP. Migration جدید ندارد. تست تکرار فنی و ثبات مانده در SQL هنوز اجرا نشده است.

## تصویب اولیهٔ مبلغ

- پس از `6ec0847`، بیمه‌گر مقصد با مجوز `ClaimFinance.ApproveInitialAmount` و احراز تازهٔ همان ارجاع و ETag می‌تواند مبلغ اولیهٔ یک پذیرش معتبر را ثبت کند. تصمیم به نسخهٔ دقیق پاسخ و مدرک مقید است، صفر معتبر است و تکرار تصویب رد می‌شود. `IApprovedAmountEvidence` باید مبنای مبلغ و شاهد را تأیید کند و ارائه‌دهندهٔ واقعی هنوز فراهم نیست. اصلاح مبلغ پس از اثر و تخصیص تخصصی در گیت Q-016/051 باقی‌اند.
- Migration `BindApprovedAmountEvidence` با اسکریپت رفت‌وبرگشت. Release با ۶۵۲ PASS، صفر FAIL و ۳۰۴ SKIP. اجرای SQL و مرورگر در انتظار حساب محدود است.

## پیگیری اعتراض

- پس از `b2e49a3`، `GET/POST .../responses/{version}/objections/{objectionId}/reviews` سابقهٔ فقط‌افزودنی و آغاز بررسی داخلی با If-Match را فراهم می‌کند. اعتراض در انتظار، در حال بررسی یا معتبر و باز مانع خاتمه است. نتیجهٔ تخصصی به سند اسکن‌شده و ارائه‌دهندهٔ معتبر `IObjectionDeterminationEvidence` وابسته است (Q-018).
- Migration `AddClaimObjectionReviews`. Release با ۶۵۲ PASS، صفر FAIL، ۳۰۴ SKIP. آزمون SQL تغییر وضعیت و گیت شواهد نوشته شده و در حساب محدود اجرا می‌شود.

## خروج از همهٔ نشست‌ها

- پس از `cc3ea0c`، `POST /api/auth/sign-out-all` با نشست جاری، HTTPS و CSRF همهٔ نشست‌های فعال همان حساب را در یک تراکنش ابطال می‌کند. ابتدا ابطال و ممیزی ثبت می‌شوند، سپس کوکی جاری پاک می‌شود.
- Migration ندارد. Release با ۶۵۴ PASS، صفر FAIL، ۳۰۵ SKIP. آزمون چند دستگاه و استقلال حساب دیگر در SQL هنوز اجرا نشده است.

## تعیین تکلیف درخواست و آمادگی خاتمه

- پس از `927fc6a`، `GET/POST .../claims/{requestId}/disposition` برای نسخهٔ نهایی، پرداخت تسویه‌شده، تصویب صفر یا رد نهایی تعیین‌تکلیف‌شده را ثبت و نمایش می‌دهد. مانده، اعتراض و مغایرت باز، دسترسی، If-Match، احراز تازه و سند دقیق کنترل می‌شوند. مسیر به ارائه‌دهندهٔ واقعی `IClaimDispositionEvidence` (Q-018/019) وابسته است. آمادگی خاتمهٔ CASE تعیین تکلیف نسخهٔ جاری را می‌سنجد.
- Migration `AddClaimDispositions`. Release با ۶۵۴ PASS، صفر FAIL، ۳۰۵ SKIP. پذیرش مبلغ صفر، ثبت تعیین تکلیف و جلوگیری از ثبت دوباره در سناریوی SQL اجرا نشده‌اند.

## فهرست روابط دوطرفهٔ سازمانی

- پس از `36a024d`، `GET /api/organization/relationships` و `GET /api/insurer/organization-relationships` به مدیر دارای `Relationship.Read` وضعیت ثبت‌شده، نسخهٔ پیشنهاد و نتیجهٔ تأییدهای همان نسخه را فقط برای سازمان نشست نشان می‌دهند.
- Migration ندارد. Release با ۶۵۴ PASS، صفر FAIL، ۳۰۵ SKIP. آزمون SQL هر دو طرف و عدم افشا برای کارگزاری نامرتبط هنوز اجرا نشده است. اختیار ایجاد و پایان رابطه و کار جاری به Q-045 وابسته است.

## لغو درخواست مدرک

- پس از `9d62837`، لغو فقط برای درخواست دارای اقلام صریحاً اختیاری و پروندهٔ پذیرندهٔ مدارک انجام می‌شود. قلم ضروری یا طبقه‌بندی‌نشده تا تعیین تکلیف مستند، مانع خاتمه می‌ماند. قفل پرونده، لغو را با خاتمه منظم می‌کند.
- Migration ندارد. Release با ۶۵۴ PASS، صفر FAIL، ۳۰۷ SKIP. آزمون SQL لغو اختیاری و حفظ الزام ضروری و طبقه‌بندی‌نشده هنوز اجرا نشده است.

## کنترل دامنهٔ ارزیابی جانی

- پس از `655500b`، پروندهٔ صرفاً جانی با گردش گزارش مالی عرضه، پذیرفته، ارسال یا تأیید نمی‌شود. دامنه هنگام تغییر زیر قفل پرونده بازسنجی می‌شود. در پروندهٔ مختلط، مسیر مالی برقرار است و مسیر تخصصی جانی به Q-063 وابسته می‌ماند.
- Migration ندارد. Release با ۶۵۴ PASS، صفر FAIL، ۳۰۸ SKIP. آزمون SQL تغییر نوع خسارت میان عرضه، پذیرش و ارسال هنوز اجرا نشده است.

## کنترل اضافه‌پرداخت و مبنای مالی خاتمه

- پس از `a3ed84e`، علاوه بر کسری و مغایرت باز، اضافه‌پرداخت و پرداخت معتبر فاقد مبلغ مصوب مستقل از ثبت گزارش مغایرت مانع خاتمه‌اند. آمادگی فقط در نبود ارائه‌دهنده، نبود مرجع شاهد را گزارش می‌کند. اجرای خاتمه همچنان شاهد همان تصمیم را می‌سنجد.
- Migration ندارد. Release با ۶۵۴ PASS، صفر FAIL، ۳۰۸ SKIP. سناریوی SQL اضافه‌پرداخت قبل و بعد از گزارش مغایرت هنوز اجرا نشده است.

## صف تخصیص ارزیاب

- پس از `dd0a14a`، `GET /api/assignments/mine` با فیلتر وضعیت و صفحه‌بندی، تخصیص‌های همان حساب و Tenant را بازمی‌گرداند. جزئیات پرونده فقط در تخصیص فعال و دامنهٔ پشتیبانی‌شده در دسترس است.
- Migration ندارد. Release با ۶۵۴ PASS، صفر FAIL، ۳۰۹ SKIP. آزمون SQL صفحه‌بندی و جداسازی حساب ارزیاب هنوز اجرا نشده است.

## تأیید دوطرفهٔ پیشنهاد سازمانی

- پس از `b816817`، `POST .../relationships/{relationshipId}/approve` و همتای بیمه‌گر با مجوز `Relationship.Approve`، If-Match، احراز تازه و شاهد دقیق نمایندگی، تأیید هر سمت را مستقل ثبت می‌کنند. فقط دو تأیید معتبر روی همان پیشنهاد، رابطهٔ موجود را فعال می‌کند. ارائه‌دهندهٔ `IRelationshipApprovalEvidence` و حدود ایجاد، قطع و ادامهٔ کار جاری به Q-045 وابسته‌اند.
- Migration ندارد. Locked Restore و Release Build موفق‌اند. ۶۵۴ PASS، صفر FAIL، ۳۰۹ SKIP. آزمون SQL دو تأیید، ETag کهنه و عدم دسترسی سازمان نامرتبط هنوز اجرا نشده است.

## ثبت بررسی پاسخ مدرک

- `e7bf4cd` و `66fa07c` بررسی نسخهٔ دقیق فایل برای همان قلم و مخاطب، تاریخچهٔ فقط‌افزودنی و کنترل مستقل قلم ضروری در آمادگی خاتمه را پوشش می‌دهند. استفادهٔ واقعی به شاهد ارسال مخاطب و اختیار بررسی Q-023/038 وابسته است.
- Migration `AddDocumentRequestItemReviews` با اسکریپت رفت‌وبرگشت. Release در checkpoint `66fa07c` با ۶۵۴ PASS، صفر FAIL، ۳۱۰ SKIP. SQL و مرورگر در حساب `IC_Developer` باقی‌اند.

## دامنهٔ فایل تخصیص ارزیاب

- پس از `66fa07c`، بارگذاری، فهرست، دریافت و اتصال به گزارش فقط در تخصیص دقیق انجام می‌شوند. در بارگذاری، وضعیت تخصیص در تراکنش دوباره بررسی می‌شود. فایل قدیمی بدون پیوند معتبر، از مسیر همان تخصیص قابل استفاده نیست و مسیر مجاز پرونده برایش برقرار است.
- Migration `BindDocumentsToAssessmentAssignment` با اسکریپت رفت‌وبرگشت. ۶۵۴ PASS، صفر FAIL، ۳۱۱ SKIP. آزمون SQL جداسازی دو تخصیص یک ارزیاب اجرا نشده است.

## تعیین تکلیف مغایرت بدون تعدیل مالی

- پس از `6d85e13`، تاریخچهٔ مغایرت به همان پرداخت و نسخه مقید است. سازمان ثبت‌کننده با مجوز مستقل، ETag درخواست، احراز تازهٔ همان مغایرت و شاهد Q-017 می‌تواند تعیین تکلیف بدون تعدیل را ثبت کند. موانع کسری، اضافه‌پرداخت و پرداخت فاقد مبنا مستقل‌اند.
- Migration `AddPaymentDiscrepancyResolutions` با اسکریپت رفت‌وبرگشت. ۶۵۴ PASS، صفر FAIL، ۳۱۱ SKIP. SQL و ارائه‌دهندهٔ واقعی `IPaymentDiscrepancyEvidence` باقی‌اند.

## ثبت پرداخت بیرونی با تخصیص تک‌گیرنده

- پس از `6bc39d0`، `POST .../payments/verified` مبلغ، پرداخت‌کننده، گیرنده و نسخهٔ رسید را به همان درخواست پذیرفته‌شده و مبلغ مصوب مقید می‌کند. یکتایی فنی درخواست و یکتایی رسید در دامنهٔ پرداخت‌کننده مستقل‌اند. تکرار مشکوک و مازاد به مغایرت بدون اثر بر مانده می‌روند.
- Migration ندارد. ۶۵۴ PASS، صفر FAIL، ۳۱۱ SKIP. مسیر عملیاتی به ارائه‌دهندهٔ واقعی Q-016/024/051 وابسته است. بررسی SQL انجام نشده است.

## اصلاح و ابطال نسخهٔ پرداخت

- پس از `306a294`، نسخهٔ اصلاحی یا ابطال فقط توسط سازمان ثبت‌کننده و با مجوز مستقل همان عمل، ETag، Idempotency-Key، احراز تازهٔ پرداخت و شاهد همان نسخه ساخته می‌شود. کلید رسید و نسخه‌های پیشین حفظ می‌شوند. تغییر اثرگذار بر مانده، گزارش مغایرت همان نسخه را ایجاد می‌کند.
- Migration `BindPaymentVersionChangesToEvidence` با اسکریپت رفت‌وبرگشت. ۶۵۴ PASS، صفر FAIL، ۳۱۱ SKIP. اتصال مرجع واقعی Q-016/017/024 و اجرای SQL باقی‌اند.

## جست‌وجو و تبدیل مختصات نشان

- پس از `6d622d9`، `POST /api/cases/{caseId}/location/search` و `/reverse` برای پیش‌نویس تحت اختیار، پیشنهاد نشانی برمی‌گردانند. درج نشانی از مسیر موجود پرونده انجام می‌شود.
- تنظیمات محرمانهٔ Host با نام‌های `Neshan__SearchApiKey` و `Neshan__ReverseApiKey` خوانده می‌شوند. `Neshan__RequestsPerDay` سقف هر پردازه را تعیین می‌کند. فقط عبارت جست‌وجو و مختصات لازم به سرویس ارسال می‌شوند.
- Migration ندارد. ۶۵۶ PASS، صفر FAIL، ۳۱۱ SKIP. پاسخ و سهمیهٔ واقعی نشان هنوز با کلید محیط Dev وارسی نشده‌اند.

## درخواست جایگزین با حفظ سابقهٔ اصل

- پس از `140bfe1`، `POST .../claims/{requestId}/replacement` با دلیل، If-Match و Idempotency-Key پیش‌نویس مستقل می‌سازد. ارجاع جایگزین به مقصد تازه و تعیین تکلیف اصل وابسته است. رسیدگی به اصل دارای پرداخت تحت Q-037 بسته می‌ماند.
- Migration `LinkClaimReplacements` با اسکریپت رفت‌وبرگشت. ۶۵۶ PASS، صفر FAIL، ۳۱۱ SKIP. آزمون SQL تکرار فنی، پیوند و گیت ارجاع هنوز اجرا نشده است.

## صف عملیاتی مغایرت

- پس از `3a07bc1`، `GET /api/claims/payment-discrepancies` مغایرت‌های باز همان کارگزاری را با مجوز مالی و پرونده، ممیزی و صفحه‌بندی قدیمی‌ترین گزارش نشان می‌دهد.
- Migration ندارد. ۶۵۶ PASS، صفر FAIL، ۳۱۱ SKIP. آزمون SQL جداسازی صف دو کارگزاری هنوز اجرا نشده است.

## کنترل شاهد در ارجاع و وضعیت پیاده‌سازی

- پس از `037ad3a`، ثبت نهایی علاوه بر مرجع Q-028، تعلق طرف‌های اقلام به پرونده و وضعیت اسکن نسخهٔ دقیق سند پوشش را بررسی می‌کند. Migration تازه ندارد.
- Locked Restore و Release Build موفق‌اند. ۶۵۶ PASS، صفر FAIL، ۳۱۱ SKIP. مدل CLM و DOC با آخرین Migration هم‌خوان است و اجرای SQL و Browser در `IC_Developer` باقی است.
- در ردیف‌های تغییرکردهٔ ماتریس قابلیت از `caa7e6c`، ۲ ردیف در دامنهٔ پیاده‌سازی کامل‌اند: چندمستاجری و اختیار منبع، و عرضه/پذیرش/تخصیص/پس‌گیری. پذیرش عملیاتی جداگانه است.
- ۱۱ ردیف پیاده‌سازی جزئی دارند: ورود/نشست کارکنان، ادارهٔ سازمان، مدرک خصوصی، درخواست مدرک، صلاحیت و ارزیابی مجدد، گزارش ارزیابی، ارجاع و پاسخ خسارت، مبلغ و پرداخت، اعتراض و خاتمه، خدمات ذخیره/اسکن/نقشه/خروجی، و ممیزی/Outbox. وزن تفصیلی سازگار با مبنای گزارش تازه در دسترس نبود. شاهد جدید برای افزایش مبنای تأییدشدهٔ اعلامی ۵۵٪ Backend و ۴۵٪ کل وجود ندارد.

## ترجمهٔ کوئری اختیار رابطهٔ سازمانی

- مبنا `1ce441b`. در `LockActiveAsync` هر دو تأییدِ همان نسخهٔ پیشنهاد با `EXISTS` بررسی می‌شوند. اعتبار زمانی، فعال‌بودن طرفین، محدودهٔ مستأجر، `HOLDLOCK` و تراکنش فراخوان حفظ شده‌اند. Migration تازه‌ای ندارد.
- Locked Restore و Release Build موفق بودند. آزمون هدفمند ۱ PASS، ۰ FAIL و ۲ SKIP داشت. اجرای `RelationshipAuthorityRequiresBothApprovalsAndBothOrganizationsActive` روی `InsuranceClaims_Test` با `IC_Developer` در وضعیت Pending Verification است.

## ورود شخصی با موبایل و OTP

- مبنا `9ed3444`. قرارداد `POST /api/auth/personal/sign-in` با `mobile` و `POST /api/auth/personal/otp` با `mobile` و `code` در OpenAPI است. نشست `Otp` بدون عضویت صادر می‌شود. حساب تازه فقط پس از اثبات کنترل شمارهٔ بدون سابقه برقرار می‌شود و رابطه یا اختیار به آن تخصیص نمی‌یابد.
- Migration `PersonalOtpChallenges`. Locked Restore و Release Build موفق، آزمون هدفمند ۱۲۶ PASS، ۰ FAIL و ۴۶ SKIP. SQL با ارائه‌دهندهٔ ساختگی SMS در انتظار اجرای مالک با `IC_Developer` است. ارسال عملیاتی به ارائه‌دهندهٔ پیکربندی‌شده نیاز دارد.
- فرمان مالک در ریشهٔ مخزن `.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLEXPRESS' -DotnetRoot 'C:\Program Files\dotnet'` است.

## تسک ۰۴ — تشخیص Tenant و برند از دامنه

- مبنا `8536150`. دامنه یا زیردامنهٔ فعال، مقصد و برند عمومی `/sign-in` را تعیین می‌کند. `/b/{key}/sign-in` روی دامنهٔ مشترک معتبر برقرار است. قرارداد JSON جاری برقرار است. تنظیمات اتصال مستقیم و پراکسی در [ADR-257](../adr/ADR-257-tenant-domains.md) آمده است.
- Migration `20261214063018_AddTenantDomains`. تولید SQL رفت‌وبرگشت، Release Build و ۳۵ آزمون نرمال‌سازی و مدل موفق‌اند. چهار آزمون SQL هدفمند Skip شدند. اجرای نهایی HTTP و SQL با مالک است.
- پیوست SQL مالک سه شکست داشت. انتظار مجوز Bootstrap و سناریوی مدرک الزامی با قواعد جاری همگام شدند. خطای ترجمهٔ فهرست روابط برای هر دو طرف بازتولید شد و تولید SQL پس از اصلاح موفق بود.

## تسک ۰۵ — نشست شخصی مقید به Tenant

- مبنا `266a648`. قرارداد شخصی در `auth.json` نسخهٔ `0.5.0` ثبت شد. روی دامنهٔ اختصاصی `/api/auth` و روی دامنهٔ مشترک `/b/{key}/api/auth` استفاده می‌شود. درخواست OTP، تأیید کد، CSRF و نشست از همان مقصد استفاده می‌کنند. شمارهٔ مشترک می‌تواند همان حساب سراسری را با نشست‌های مستقل به کار گیرد و عضویت به نشست شخصی داده نمی‌شود.
- Migration `20261214070734_BindPersonalSessionsToTenant` رکوردهای شخصی فعال و فاقد مقصد نسخهٔ قبل را لغو می‌کند. تولید SQL رفت‌وبرگشت موفق بود. اجرای SQL روی `InsuranceClaims_Test` با مالک است.
- Release Build و تست معماری موفق‌اند. مجموعهٔ هدفمند HTTP و مدل ۱۲۵ موفق و ۴۸ Skip داشت. دو سناریوی SQL جداسازی، دامنهٔ اختصاصی و مسیر مشترک را پوشش می‌دهند.

## تسک ۰۶ — نشست کارکنان مقید به Tenant

- شاخهٔ `dev/backend-continuation`، مبنای تسک `b4d5661` و والد Commit تحویل `0c2a27c`. مقصد معتبر دامنه، عضویت‌های قابل انتخاب، چالش MFA، نشست، برند و خروج از همهٔ نشست‌های کارکنان را محدود می‌کند. مسیرهای کارکنان روی میزبان مشترک برقرارند. رفتار دامنه در `auth.json` نسخهٔ `0.6.0` ثبت شد.
- Migration `20261214081219_BindStaffSessionsToTenant` نشست‌ها و چالش‌های فعال قدیمی کارکنان را که مقصدشان ثبت نشده لغو می‌کند.
- Locked Restore و Release Build موفق بودند. ۴۳ تست معماری و ۲۳۶ تست هدفمند موفق، صفر شکست و ۶۵ Skip. سناریوهای جدید دو کارگزاری روی SQL آزمایشی با مالک اجرا می‌شوند. فرمان در ریشهٔ مخزن `.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet'` است.

## تسک ۰۵-R01 — آزمون خاتمه پرونده

- مبنا `b4d5661`. علت ۴۰۳ در بازبینی مدرک، نبود مجوز `DocumentRequest.Read` در Fixture آزمون خاتمه بود. همان مجوز به Fixture اضافه شد. Build نسخهٔ Release و ۱۴۰ آزمون هدفمند موفق بودند. آزمون SQL در وضعیت Pending Verification با مالک است.

## تسک ۰۶-R01 — اصلاح سه شکست آزمون SQL

- مبنا `70b51cb`. مقدار `PersonalTenantId` در Fixture نشست شخصی تنظیم شد تا قید Tenant در دو آزمون `Context` و `Lifetime` برقرار باشد. `BindStaffSessionsToTenant` به فهرست مستقل Migrationهای IAM افزوده شد.
- Release Build و ۲۸ آزمون مدل موفق بودند. فیلتر دقیق سه مورد تأیید شد و هر سه بدون اتصال SQL در وضعیت Skip ماندند. اجرای واقعی با مالک در `IC_Developer` روی `lpc:localhost\SQLSERVER2019` و `InsuranceClaims_Test` است.

## تسک ۰۷ — مدیریت دامنهٔ کارگزاری

- مبنا `70b51cb` و والد تحویل `d6922d0`. در `organizations.json` نسخهٔ `0.2.0`، ثبت غیرفعال با `POST /api/organization/domains` و بدنهٔ `{"hostname":"broker.example.test"}`، فهرست، جزئیات و غیرفعال‌سازی با `If-Match` برای مدیر دارای مجوز همان کارگزاری ثبت شده‌اند. غیرفعال‌سازی نام را برای همان کارگزاری نگه می‌دارد. مسیر فعال‌سازی تا تصویب روش احراز مالکیت پاسخ `domain_ownership_verification_unavailable` می‌دهد.
- Migration `20261214084338_AddTenantDomainAdministration` شناسهٔ پایدار، نسخهٔ رکورد و مجوزهای مستقل مدیر کارگزاری را اضافه می‌کند. تولید SQL رفت‌وبرگشت، Locked Restore و Release Build موفق‌اند.
- ۹۰ آزمون هدفمند و ۴۳ آزمون معماری موفق بودند. ۶۵ SQL Skip شامل سناریوهای جدید دو کارگزاری در انتظار اجرای مالک‌اند. فرمان مالک در `IC_Developer` ‏`.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet'` است.

## تسک ۰۷-A — استقرار کنترل‌شدهٔ White Label

- مبنا `473e9d4`. ثبت و فعال‌سازی از HTTP کارگزاری به فرمان `manage-tenant-domain` برای مدیر مجاز استقرار منتقل شدند. رکورد تأیید محافظت‌شده به دامنه، Tenant، نسخه و مسیر نصب مقید است. قرارداد مشاهده و غیرفعال‌سازی در `organizations.json` نسخهٔ `0.3.0` است. Migration تازه لازم نیست.
- `TenantRouting__PathBase` برای Backend پیش از مسیریابی و احراز اعمال می‌شود. وابستگی‌های مرحلهٔ Frontend و نمونهٔ تأیید استقرار در [ADR-257](../adr/ADR-257-tenant-domains.md) ثبت شده‌اند.
- Release Build در خروجی جدا، ۱۷۷ تست هدفمند و ۴۳ تست معماری موفق بودند. ۵۵ مورد SQL Skip شدند. اجرای واقعی با مالک در `IC_Developer` روی `lpc:localhost\SQLSERVER2019` و `InsuranceClaims_Test` است.

## تسک ۰۷-R01 — پاسخ رد ثبت و فعال‌سازی از HTTP

- مبنا `6606ecf`. سیاست پیش‌فرض IAM هر دو POST بدون عملیات تعریف‌شده را برای کاربر واردشده با `403 access_denied` رد می‌کند. آزمون SQL همین پاسخ، نبود رکورد پس از ثبت ردشده و ثبات مالک، وضعیت و نسخه پس از فعال‌سازی ردشده را می‌سنجد. ثبت و فعال‌سازی در فرمان محلی `manage-tenant-domain` انجام می‌شوند.
- Release Build و ۱۲ تست هدفمند موفق بودند. تست SQL هدفمند Skip شد و مالک آن را در `IC_Developer` برای `InsuranceClaims_Test` روی `lpc:localhost\SQLSERVER2019` اجرا می‌کند.

## تسک ۰۸ — ارتباط حساب شخصی با پرونده

- شاخهٔ `dev/backend-continuation`، Checkpoint `6606ecf` و والد تحویل `d02c630`. در `cases.json` نسخهٔ `0.5.0`، فهرست و جزئیات `/api/personal/cases` در مقصد نشست OTP فقط نمای کمینهٔ پروندهٔ ثبت‌شده و نقش مستقیم همان شخص را می‌دهند. روی میزبان مشترک پیشوند `/b/{key}` لازم است.
- تأیید از `POST /api/cases/{caseId}/parties/{partyId}/personal-grants` با بدنهٔ نمونهٔ `{"evidenceId":"5c33215d-e3ce-40e5-be5c-9b954bc161a9"}` و لغو از زیرمسیر `/revoke` با `decisionReference` انجام می‌شود. هر دو مجوز مستقل، احراز تازهٔ تعریف‌شده در `auth.json` نسخهٔ `0.7.0`، CSRF و `If-Match` می‌خواهند. ثبت تکراری رد می‌شود و تغییر یا حذف طرف، رابطهٔ قبلی را با ممیزی لغو می‌کند.
- فعال‌سازی در انتظار Q-055 است. نوع شاهد مستقل و مرجع مجاز احراز باید تصویب و راستی‌آزما متصل شود. بدون آن پاسخ `personal_case_evidence_unavailable` است. مجوز `Case.PersonalGrant.Manage` به نقش‌های موجود خودکار تخصیص داده نشده است. شروط بهره‌برداری حساس Q-057/Q-065 برقرارند.
- Migration `20261214185358_AddPersonalCaseGrants` و تولید SQL رفت‌وبرگشت موفق‌اند. Release Build، ۱۸۴ آزمون هدفمند و ۴۳ آزمون معماری موفق، صفر شکست و ۲۶ Skip SQL. دو سناریوی جدید روی `InsuranceClaims_Test` در `lpc:localhost\SQLSERVER2019` در انتظار اجرای مالک هستند.

## تسک ۰۸-R01 — سیاست نشست شخصی و نسخهٔ شاهد

- مبنا `9e5c1ac`. هر دو GET قرارداد موجود سیاست صریح `personal-session` دارند. فهرست مستقل علاوه بر دو GET، مجوز کارمندی `Case.PersonalGrant.Manage` را برای دو POST اعطا و لغو بررسی می‌کند.
- تطبیق دقیق Verifier آزمایشی با ETag کوتیشن‌دار به‌جای نسخهٔ خام، مسیر هر دو `409 personal_case_evidence_unavailable` را مشخص کرد. آزمون کد Problem Details هر دو رد را می‌خواند و سپس با نسخهٔ خام انتظار `200` و `412 stale_version` دارد.
- Release Build موفق بود. در اجرای دقیق سه تست، دو Policy پاس و سناریوی SQL به‌علت نبود نشست `IC_Developer` Skip شد. اجرای واقعی روی `lpc:localhost\SQLSERVER2019` و `InsuranceClaims_Test` با مالک است.

## تسک ۰۹ — پاسخ مستقیم شخص به درخواست مدرک

- Checkpoint `9e5c1ac` و والد تحویل `198e581`. در `cases.json` نسخهٔ `0.6.0`، مسیر شخصی `GET /api/personal/cases/{caseId}/document-requests` و جزئیات `/{requestId}` فقط اقلام خطاب‌شده به طرف دارای مجوز مستقیم جاری را می‌دهند. روی میزبان مشترک، پیشوند `/b/{key}` به همین مسیر افزوده می‌شود.
- ارسال به `POST /api/personal/cases/{caseId}/document-requests/{requestId}/items/{itemId}/responses` با CSRF، نسخهٔ درخواست در `If-Match` و بدنهٔ خام PDF/JPEG/PNG تا ۱۰ MiB انجام می‌شود. شناسهٔ قلم، مجوز، نسخهٔ خصوصی و Audit در تراکنش ثبت می‌شوند. فایل پاک پس از اسکن در انتظار تصمیم بازبین می‌ماند و ارسال، درخواست را باز نگه می‌دارد.
- مانع انتشار Q-055 همچنان «شاهد هویت و حقوق مکتوب لازم است» است. مالک باید با متخصص هویت و حقوق نوع شاهد و مدرک مستقل، مرجع مجاز احراز و اعتراض بیرونی، و شرایط فرد کم‌سن یا فاقد امکان پیگیری را تصویب کند و راستی‌آزما و اختیار صریح `Case.PersonalGrant.Manage` را برای بررسی‌کنندهٔ مجاز کارگزاری مالک فراهم کند. پاسخ شخصی به مجوز جاری وابسته است و بازبینی مدرک گیت شاهد مستقل خود را دارد.
- Migration `20261214194024_AddDocumentRequestSubmissions` و تولید SQL رفت‌وبرگشت موفق‌اند. Release Build، ۱۲۹ آزمون هدفمند و ۴۳ آزمون معماری موفق بودند. ۶۶ آزمون SQL از جمله سناریوی جدید `DirectDocumentResponse_IsBoundToTheAddressedPartyAndRequiresScanAndHumanReview` Skip شدند. اجرای واقعی با مالک در `IC_Developer` روی `lpc:localhost\SQLSERVER2019` و `InsuranceClaims_Test` است.


## تسک ۱۰ — مدیریت مرکزی سازمان‌ها

- Checkpoint `8faa7e3` و شاخه `dev/backend-continuation`. قراردادها در `organizations.json` نسخهٔ `0.4.0`، `branding.json` نسخهٔ `0.2.0` و `auth.json` نسخهٔ `0.8.0` ثبت شدند. `/api/platform/organizations` فهرست و جزئیات هر دو نوع سازمان، ایجاد با شناسهٔ از پیش انتخاب‌شده، ویرایش نام و انتصاب اولیه را ارائه می‌کند. ثبت مجدد شناسه یا نام هم‌نوع پس از حذف فاصله‌های ابتدا و انتها و بدون تمایز بزرگی حروف با `409 organization_exists` رد می‌شود. مسیر `/{organizationId}/brand` همان گردش نسخه‌دار رنگ‌های کارگزاری را به کار می‌گیرد.
- ورود روی میزبان مشترک با `platform: true` و اعطای جاری IAM، نشست سراسری مستقل و MFA می‌خواهد. عملیات تغییردهنده CSRF، `If-Match` و `X-Fresh-MFA-Code` می‌خواهند و اثر و ممیزی را در یک تراکنش ثبت می‌کنند. انتصاب فقط برای حساب کارمند فعال و با نقش ثابت متناسب با نوع سازمان انجام می‌شود. برای بیمه‌گر معرفی‌نامه و تأیید معتبرِ مقید به سازمان، نسخه و نامزد از `IInitialInsurerAdministratorEvidence` لازم است.
- Migrationها `20261214201342_AddPlatformOrganizationSessions` و `20261214201343_AddPlatformOrganizationAdministration`. تولید SQL رفت‌وبرگشت و Release Build موفق بودند. ۵۷ تست هدفمند، ۳۹ `AuthorizationPolicyTests` و ۴۳ تست معماری موفق بودند. دو سناریوی `SqlPlatformOrganizationTests` Skip شدند.
- پیگیری مالک شامل اجرای `.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet'` در `IC_Developer` برای `InsuranceClaims_Test`، فراهم‌کردن اعطای سراسری تحت ADR-083 و اتصال راستی‌آزمای معرفی و تأیید بیمه‌گر است. مسیر انتصاب بیمه‌گر تا تأمین شاهد معتبر پاسخ `409 insurer_nomination_evidence_unavailable` دارد.


## تسک ۱۱ — تفویض اختیارات سازمانی

- Checkpoint `7aa7caa` و شاخهٔ `dev/backend-continuation`. قرارداد `delegations.json` نسخهٔ `0.1.0` مسیرهای اعطا، فهرست و جزئیات، و لغو کارگزاری، بیمه‌گر و مدیریت سراسری را ثبت می‌کند. `auth.json` نسخهٔ `0.9.0` چالش Fresh MFA مقید به عمل و شناسهٔ اعطا و در مسیر سراسری به سازمان مقصد را ثبت می‌کند. ایجاد با شناسهٔ انتخاب‌شده و `If-Match: "0"` و لغو با ETag جاری انجام می‌شود.
- مدیر سراسری دارای اعطای جاری برای یک عمل، مجوز اجرا یا سقف تفویض صریح ایجاد می‌کند. مدیر سازمانی با سقف معتبر فقط مجوز اجرای همان عمل را برای عضویت و نقش موجود همان سازمان و تا پایان اعتبار مصدر و مقصد اعطا می‌کند. مجوزهای این برش `Brand.Read`، `Brand.Manage`، `Brand.Publish`، `ClaimReferral.Read`، `ClaimReferral.StartReview` و `ClaimReferral.Respond` هستند. اعطای به خود رد می‌شود. لغو یا انقضای سقف، نقش یا عضویت در درخواست بعدی اثر می‌کند. وضعیت نقش/عضویت از ORG دوباره خوانده می‌شود و اثر و Audit در یک تراکنش ثبت می‌شوند.
- Migration `20261214205718_AddOrganizationAuthorityDelegations` و تولید SQL رفت‌وبرگشت موفق‌اند. Release Build، ۵۵ تست هدفمند، ۳۹ `AuthorizationPolicyTests` و ۴۳ تست معماری موفق بودند. ۲۰ مورد SQL شامل سناریوی تازهٔ `SqlOrganizationDelegationTests` Skip شدند.
- مالک تست واقعی را با `.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet'` در `IC_Developer` برای `InsuranceClaims_Test` اجرا می‌کند. بهره‌برداری از مسیر سراسری به اعطای معتبر IAM طبق ADR-083 وابسته است. افزایش دامنهٔ عملیاتی، از جمله ریزتفویض مالی و دامنه‌های جزئی سازمانی، تابع تصمیم و شاهد Q-004 و Q-042 است.


## تسک ۱۰-R01 — رفع خطای خواندن سازمان سراسری

- Checkpoint `1148aeb` روی `dev/backend-continuation`. بازتولید HTTP با هویت ساختگی و اتصال SQL مسدود، برای هر دو GET جزئیات و فهرست پاسخ `500 application/problem+json` با کد `unexpected_failure` ثبت کرد. EF Core فیلتر و ترتیب روی DTO ساخته‌شده با سازندهٔ positional را به SQL ترجمه نمی‌کرد. تست در خط ۷۴، `displayName` را از بدنهٔ خطا می‌خواند.
- مقداردهی پراپرتی‌ها در نگاشت DTO، ترجمهٔ هر دو کوئری SQL Server را اصلاح کرد. پاسخ موفق و OpenAPI همچنان همان فیلدها را دارند. Fixture هنگام شکست خواندن، StatusCode و بدنه را گزارش می‌کند. Release Build، ۲۶ تست هدفمند، ۳۹ `AuthorizationPolicyTests` و ۴۳ تست معماری موفق بودند. دو سناریوی SQL Skip شدند.
- برای اجرای فقط آزمون گزارش‌شده، مالک این فرمان را از ریشهٔ مخزن در `IC_Developer` اجرا کند.

```powershell
$env:IC_TEST_SQL='Server=lpc:localhost\SQLSERVER2019;Database=InsuranceClaims_Test;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5'; & 'C:\Program Files\dotnet\dotnet.exe' test --project tests/InsuranceClaims.Integration.Tests/InsuranceClaims.Integration.Tests.csproj -c Release --filter-method 'InsuranceClaims.Integration.Tests.SqlPlatformOrganizationTests.CreateRenameAndAppointRequireBoundFreshMfaAndAreAudited'
```

## تسک ۱۲ — تعلیق و بازیابی سازمان

- Checkpoint `1148aeb` و والد تحویل `bbb74d9` روی `dev/backend-continuation`. مسیرهای `POST /api/platform/organizations/{organizationId}/suspend` و `/reactivate` در `organizations.json` نسخهٔ `0.5.0` و چالش مقید به عملیات، سازمان و نسخه در `auth.json` نسخهٔ `0.10.0` ثبت شده‌اند. هر دو عملیات به مجوز سراسری، CSRF، Fresh MFA، `If-Match` و `decisionReference` نیاز دارند.
- تعلیق تجاری و امنیتی هر دو نوع سازمان، وضعیت، سابقهٔ تصمیم، Audit و لغو نشست کارکنان همان سازمان را در یک تراکنش ثبت می‌کند. بررسی عضویت و وضعیت سازمان با صدور نشست و ثبت تازه هماهنگ است. خواندن شخصی با مجوز مستقل برقرار می‌ماند. ارسال مدرک شخصی تا تعیین تکلیف کار جاری متوقف است (`cases.json` نسخهٔ `0.7.0`). بازیابی به نشست یا اختیار لغوشده اثری نمی‌دهد.
- Migrationهای `20261215200312_IndexOrganizationSessions` و `20261215200313_AddOrganizationAccessHistory` با مدل EF منطبق‌اند و تولید SQL رفت‌وبرگشت موفق بود. Release Build، ۱۲۹ تست هدفمند، ۳۹ `AuthorizationPolicyTests` و ۴۳ تست معماری موفق بودند. ۴۲ سناریوی SQL در اجرای هدفمند Skip شدند.
- مالک سناریوهای واقعی را با `IC_Developer` روی `lpc:localhost\SQLSERVER2019` و `InsuranceClaims_Test` اجرا می‌کند. تصمیم و شواهد Q-039/Q-052 برای ادامهٔ کار جاری و راستی‌آزمای `IOrganizationReactivationEvidence` لازم‌اند. بازیابی تا تأمین شاهد معتبر با `409 organization_reactivation_evidence_unavailable` بسته می‌ماند.

## رفع رگرسیون تسک‌های ۱۰ و ۱۲

- Checkpoint `26457c2`. پیکربندی JSON برای `PlatformOrganizationDetail` با ترکیب `required` و `JsonIgnore` روی `rowVersion`، خطای `InvalidOperationException` را بازتولید کرد. پاسخ‌های ایجاد پس از ثبت تراکنش و Audit هنگام سریال‌سازی شکست می‌خوردند. در هر دو سناریوی تعلیق، Fixture پیش از کنترل وضعیت HTTP، `ETag` خالیِ پاسخ GET را می‌خواند.
- نسخه برای کنترل هم‌زمانی داخل Backend و در هدر `ETag` باقی است. آزمون رگرسیون قرارداد JSON و پیام دقیق شکست HTTP اضافه شد. قرارداد، Migration و گیت‌های مجوز تغییری ندارند.
- Locked Restore و Release Build موفق بودند. ۶۲ آزمون هدفمند، ۳۹ `AuthorizationPolicyTests` و ۴۳ آزمون معماری پاس شدند. چهار مورد `SqlPlatformOrganizationTests` برای اجرای مالک در `IC_Developer` روی `lpc:localhost\SQLSERVER2019` باقی ماندند.

## تسک ۱۳ — داشبورد و گزارش عملیاتی

- Checkpoint `26457c2` و والد تحویل `a74dca5`. قرارداد `reporting.json` نسخهٔ `0.1.0` مسیرهای `/api/reports/{cases|assessments|referrals|payments}`، همتایان سراسری در `/api/platform/reports` و نماهای ارزیاب و بیمه‌گر را ثبت می‌کند. گزارش حالت جاری، شمارش، فیلتر تاریخ UTC، وضعیت و صفحه‌بندی دارد. پروندهٔ مختومه و تکراری حالت مستقل دارند. گزارش بیمه‌گر فقط آخرین نسخهٔ ارجاع مجاز هر درخواست را در رابطهٔ جاری می‌بیند.
- شمارش پیش از صفحه‌بندی در SQL و در دامنهٔ مجاز انجام می‌شود. مبلغ فقط از آخرین نسخهٔ `Valid` هر پرداخت محاسبه و به‌صورت رشتهٔ دقیق ریال ارائه می‌شود. خواندن صفحه و جمع از دادهٔ جاری انجام می‌شود. Migration لازم نبود.
- Release Build، ۲۳ آزمون هدفمند، ۳۹ `AuthorizationPolicyTests` و ۴۳ آزمون معماری پاس شدند. ۲۵ سناریوی SQL Skip شدند. مالک در `IC_Developer` روی `lpc:localhost\SQLSERVER2019` گزارش پروندهٔ مختومه، پرداخت معتبر و ارجاع بیمه‌گر را بررسی می‌کند. شاخص‌های تکمیلی، مجوز مستقل گزارش مدیریتی سازمان و خروجی Excel/PDF در انتظار تصمیم Q-054 هستند.

## تسک ۱۴ — صندوق اعلان درون‌برنامه‌ای

- Checkpoint `cd5a5f2` روی `dev/backend-continuation`. قرارداد `notifications.json` نسخهٔ `0.1.0` در مسیرهای `/api/notifications` و `/api/personal/notifications` فهرست صفحه‌بندی‌شده، فیلتر `unreadOnly`، شمارش خوانده‌نشده و ثبت اولین زمان خواندن را تعریف می‌کند. پیش‌نمایش ثابت است و دسترسی به منبع در هر درخواست بازسنجی می‌شود.
- Migration `20261215213914_AddInAppNotifications` جدول `Ntf_InAppNotification` را می‌سازد. ثبت اعلان و تأیید مصرف رویداد Outbox در یک تراکنش‌اند. فعال‌شدن تولید اعلان به نگاشت مصوب گیرنده و کانال در Q-053 وابسته است. SMS همچنان پیکربندی نشده است.
- Locked Restore و Release Build موفق بودند. ۶۳ آزمون هدفمند و مجوز و ۴۳ آزمون معماری پاس شدند. صفر شکست و ۱۴ Skip وابسته به SQL ثبت شد. اسکریپت رفت‌وبرگشت Migration تولید شد.
- مالک در `IC_Developer` روی `InsuranceClaims_Test` با `.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet'` مجموعه را اجرا می‌کند. موارد مرتبط `SqlInAppNotificationTests`، `SqlOutboxTests` و `SqlSchemaTests` هستند.

## تسک ۱۴-R01 — ثبت NTF در آزمون مدل

- Checkpoint `3d2b1a6`. کارخانهٔ `SchemaModelTests` اکنون مدل واقعی `NtfDbContext` را برای `Ntf_` باز می‌کند. چهار شکست گزارش‌شده در بررسی Snapshot، نام و Schema جدول، انواع ستون و فهرست جدول‌ها رفع شدند. Migration موجود `20261215213914_AddInAppNotifications` با مدل منطبق است.
- Locked Restore و Release Build موفق بودند. ۳۳ آزمون مدل Schema، ۸ آزمون هدفمند و ۴۳ آزمون معماری پاس شدند. صفر شکست و ۱۱ Skip وابسته به SQL ثبت شد. بازاجرای مجموعه روی `InsuranceClaims_Test` با مالک است.

## تسک ۱۵ — ثبت دستی اشتراک کارگزاری

- Checkpoint `53c091f` با نتیجهٔ SQL تسک ۱۴ برابر ۸۹۸ پاس، صفر شکست و یک Skip مرورگر طبق گزارش مالک. تسک ۱۵ بخش مستقل P1-01 را طبق ADR-028 و Q-041 پیاده می‌کند. `GET/POST /api/platform/organizations/{organizationId}/subscription` در `organizations.json` نسخهٔ `0.6.0` سابقهٔ صفحه‌بندی‌شده و ثبت نسخهٔ جدید را ارائه می‌کنند. ثبت به نشست سراسری معتبر، CSRF، `If-Match` و Fresh MFA مقید به کارگزاری و نسخه نیاز دارد (`auth.json` نسخهٔ `0.11.0`).
- Migration `20261215225326_AddBrokerageSubscriptionRecords` فقط `dbo.Org_SubscriptionRecord` را اضافه می‌کند. دوره، کد وضعیت ثبت‌شده و مرجع تصمیم با نسخه و Audit اتمیک حفظ می‌شوند. کد ثبت‌شده و رسیدن به پایان دوره در تصمیم دسترسی سازمان دخالت ندارند.
- Locked Restore، Release Build و تطابق Snapshot موفق بودند. SQL رفت‌وبرگشت تولید شد. ۹۹ آزمون هدفمند و مجوز و ۴۳ آزمون معماری پاس شدند. صفر شکست و ۱۴ Skip وابسته به SQL ثبت شد. مالک مجموعهٔ SQL را روی `InsuranceClaims_Test` اجرا می‌کند، به‌ویژه `SqlPlatformOrganizationTests.SubscriptionHistoryRequiresBoundMfaAndDoesNotChangeOrganizationAccess` و `SqlSchemaTests`.

## تسک ۱۶ — تاریخچهٔ تعلیق و بازیابی سازمان

- Checkpoint `d5d44edb63b859e58657584925efb324e1ff09ee`. ‏`GET /api/platform/organizations/{organizationId}/access-history?page=1` در `organizations.json` نسخهٔ `0.7.0` برای نشست سراسری معتبر با MFA، حداکثر ۵۰ تصمیم را به ترتیب نزولی زمان و شناسه برمی‌گرداند. منبع `Org_OrganizationAccessChange` است. مشاهده با `PlatformOrganization.ReadAccessHistory` و شاهد کلاس B پیش از ارسال پاسخ ثبت می‌شود.
- Locked Restore و Release Build موفق بودند. ۲۳ آزمون هدفمند، ۳۹ آزمون مجوز و ۴۳ آزمون معماری پاس شدند. صفر شکست و ۶ Skip وابسته به SQL ثبت شد. Migration نیاز نبود. اجرای `SqlPlatformOrganizationTests` روی `InsuranceClaims_Test` با حساب `IC_Developer` برای مالک باقی است.

## تسک ۱۷ — تاریخچهٔ رابطهٔ کارگزاری و بیمه‌گر

- Checkpoint `be8425b9f59ef86c886b54432f49cb52d7c13fc8`. مالک اجرای SQL تسک ۱۶ را با ۶ PASS، صفر FAIL و صفر SKIP تأیید کرد. ‏`GET /api/platform/organization-relationships/{relationshipId}/history` در `organizations.json` نسخهٔ `0.8.0` تصمیم‌های ثبت‌شدهٔ هر دو طرف را با `page`، `pageSize` و `nextPage` و ترتیب نزولی زمان و شناسه ارائه می‌کند. نشست سراسری معتبر با MFA لازم است و مشاهده با `PlatformRelationship.ReadHistory` در کلاس B ثبت می‌شود.
- منبع رویدادها `Org_RelationshipApproval` است. سطر رابطه فقط وضعیت فعلی، شناسهٔ پیشنهاد و بازهٔ اعتبار را دارد. Audit تأیید نیز فقط خود تأیید را ثبت می‌کند و شاهد مستقل برای ایجاد پیشنهاد، فعال‌سازی، تعلیق، پایان یا دیگر تغییرات وضعیت وجود ندارد. Migration لازم نبود.
- Locked Restore و Release Build نهایی بدون خطا و هشدار بودند. آزمون‌های هدفمند، مجوز و قرارداد ۷۰ PASS و ۴ SQL SKIP داشتند و ۴۳ آزمون معماری پاس شدند. مالک `SqlOrganizationRelationshipTests` را روی `InsuranceClaims_Test` با حساب `IC_Developer` اجرا می‌کند.

## تسک ۱۸ — فهرست سراسری روابط کارگزاری و بیمه‌گر

- Checkpoint `6a7b6559cc962e9d936a46cd7ce69778433879d5` با تأیید مالک برای SQL تسک ۱۷، برابر ۴ PASS و صفر FAIL. برش خواندنی P1-01 طبق ADR-027 و ADR-028، ‏`GET /api/platform/organization-relationships?page=1` را در `organizations.json` نسخهٔ `0.9.0` اضافه می‌کند. پاسخ حداکثر ۵۰ رکورد با نام و شناسهٔ طرفین، نسخهٔ پیشنهاد، وضعیت ثبت‌شده، بازهٔ اعتبار و `nextPage` دارد. نشست سراسری با MFA لازم است و `PlatformRelationship.List` با شاهد کلاس B ثبت می‌شود.
- ایجاد و پایان رابطه، شواهد نمایندگی برای تأیید و تعیین تکلیف کار جاری به Q-045 وابسته‌اند. تکمیل ثبت چرخهٔ رابطه به همین گردش مصوب وابسته است. Migration لازم نبود.
- Locked Restore و Release Build بدون خطا و هشدار بودند. ۷۲ آزمون هدفمند، مجوز و قرارداد و ۴۳ آزمون معماری پاس شدند. صفر FAIL و ۵ SQL SKIP در اجرای توسعه ثبت شد. مالک سپس اجرای `SqlOrganizationRelationshipTests.PlatformDirectoryPagesStoredRelationshipsAcrossBrokeragesAndAuditsReads` را روی SQL Server برای SHA ‏`ed5d18519c82fa67f576b51b2c2414b0d389089c` با ۱ PASS از ۱ آزمون تأیید کرد.

## تسک ۱۹ — فهرست سراسری عضویت‌های یک سازمان

- Checkpoint `ed5d18519c82fa67f576b51b2c2414b0d389089c`. برش خواندنی P1-01 طبق FR-027 و ADR-027/028 در `organizations.json` نسخهٔ `0.10.0` مسیر `GET /api/platform/organizations/{organizationId}/memberships?page=1` را اضافه می‌کند. حداکثر ۵۰ عضویت همان کارگزاری یا بیمه‌گر با شناسهٔ حساب و عضویت، شناسهٔ ورود IAM، وضعیت، تاریخ‌های مؤثر و نقش‌های سازمانی دارای اعطای معتبر برمی‌گردد. ترتیب بر اساس شروع عضویت و سپس شناسه است. مشاهده با نشست سراسری MFA و شاهد کلاس B ‏`PlatformOrganization.ListMemberships` ثبت می‌شود.
- Locked Restore و Release Build بدون خطا و هشدار بودند. ۱۲۱ آزمون هدفمند، قرارداد، مجوز و مدل و ۴۳ آزمون معماری پاس شدند. صفر FAIL و ۷ SQL SKIP در اجرای توسعه ثبت شد. Migration نیاز نبود. مالک سپس اجرای دو سناریوی Task 19 روی SQL Server را برای SHA ‏`81da2d7387791fcc855665534a86ae85f9829b2e` با ۲ PASS، صفر FAIL و صفر SKIP تأیید کرد. تسک ۱۹ بسته شد.

## تسک ۲۰ — تاریخچهٔ اعطای نقش عضویت

- Checkpoint `81da2d7387791fcc855665534a86ae85f9829b2e`. برش خواندنی P1-01 طبق FR-027 و ADR-027/060 در `organizations.json` نسخهٔ `0.11.0` مسیر `GET /api/platform/organizations/{organizationId}/memberships/{membershipId}/role-grants?page=1` را اضافه می‌کند. پاسخ حداکثر ۵۰ اعطای ثبت‌شدهٔ همان عضویت را به ترتیب نزولی آغاز اعتبار و شناسه ارائه می‌کند. سیاست سراسری MFA و شاهد کلاس B ‏`PlatformOrganization.ListMembershipRoleGrants` برقرارند.
- وضعیت و تاریخ‌های اثر از `Org_MembershipRoleGrant` و کد نقش از تعریف ORG می‌آیند. زمان و عامل اعطا یا لغو فقط از شاهد کلاس A مرتبط با همان اعطا خوانده می‌شوند. افزوده‌شدن مجوز به نقش موجود شاهد ایجاد اعطا نیست. نبود شاهد به مقدار تهی می‌انجامد. Migration لازم نبود.
- Locked Restore و Release Build بدون خطا و هشدار بودند. ۸۹ آزمون هدفمند، مجوز و قرارداد و ۴۳ آزمون معماری پاس شدند. صفر FAIL و ۲۷ SQL SKIP در اجرای توسعه ثبت شد. مالک سپس اجرای دو سناریوی Task 20 روی SQL Server را برای SHA ‏`be3950cf83e974415ca653b42768242c2d2b7bba` با ۲ PASS، صفر FAIL و صفر SKIP تأیید کرد. همان SHA روی شاخهٔ مقصد در `origin` بررسی شد و تسک ۲۰ بسته شد.

## تسک ۲۱ — کاتالوگ خواندنی مجوزهای نقش سازمانی

- Checkpoint `be3950cf83e974415ca653b42768242c2d2b7bba`. بخش خواندنی نقش و مجوز P1-01 طبق FR-027، AC-025 و ADR-027 با مسیر `GET /api/platform/organizations/{organizationId}/roles/{roleId}/permissions?page=1` در `organizations.json` نسخهٔ `0.12.0` ارائه شد. مدل‌های موجود `OrganizationRole`، `RolePermission` و `Permission` منبع پاسخ‌اند. هر صفحه حداکثر ۵۰ پیوند ثبت‌شدهٔ نسخهٔ جاری نقش را همراه با نسخهٔ مستقل مجوز و تاریخ پایان پیوند می‌دهد. نشست سراسری با MFA لازم است و مشاهده با `PlatformOrganization.ReadRolePermissions` در کلاس B ثبت می‌شود.
- Locked Restore و Release Build بدون خطا و هشدار بودند. ۲ آزمون هدفمند، ۴۵ آزمون مجوز و قرارداد، و ۴۳ آزمون معماری پاس شدند. صفر FAIL و یک SQL SKIP در اجرای توسعه ثبت شد. Migration لازم نبود. مالک سپس اجرای سناریوی Task 21 روی SQL Server را برای SHA ‏`fbf70b36ed68edeede65f2df9dcce1e1bfe81816` با ۱ PASS، صفر FAIL و صفر SKIP تأیید کرد. همان SHA در `origin` بررسی شد و تسک ۲۱ بسته شد.

## تسک ۲۲ — فهرست سراسری حساب کارکنان و عضویت‌های حساب

- Checkpoint `fbf70b36ed68edeede65f2df9dcce1e1bfe81816`. ‏FR-027 و AC-025 خواندن سراسری حساب و عضویت را در P1-01 پوشش می‌دهند و FR-030، AC-028 و ADR-012 استقلال عضویت‌های یک حساب در چند سازمان را مشخص می‌کنند. ‏`GET /api/platform/accounts?page=1` و ‏`GET /api/platform/accounts/{accountId}/memberships?page=1` در `organizations.json` نسخهٔ `0.13.0` با حداکثر ۵۰ رکورد و نشست سراسری MFA ارائه شدند. حساب کارکنان از سابقهٔ `StaffCredential` شناسایی می‌شود و شناسهٔ ورود فقط از اعتبارنامهٔ لغونشده می‌آید. عضویت‌ها با `AccountId` و نقش‌های دارای اعطای معتبر خوانده می‌شوند. مشاهده با `PlatformAccount.List` یا `PlatformAccount.ListMemberships` در کلاس B ثبت می‌شود.
- Locked Restore و Release Build بدون خطا و هشدار بودند. ۹۴ آزمون غیر SQL و ۴۳ آزمون معماری، همه با صفر FAIL و صفر SKIP، پاس شدند. Migration لازم نبود. مالک اجرای دو سناریوی `SqlPlatformAccountDirectoryTests` روی `InsuranceClaims_Test` را برای SHA ‏`a88ee965ff51d40e82b65ddb76d0b058f67ed2bc` با ۲ PASS، صفر FAIL و صفر SKIP تأیید کرد. تسک ۲۲ بسته شد.

## تسک ۲۳ — فهرست و جزئیات اعطای نقش سراسری

- Checkpoint `a88ee965ff51d40e82b65ddb76d0b058f67ed2bc`. برش خواندنی P1-01 طبق FR-026 تا FR-028، AC-025/040/082/083 و ADR-058/083 در `organizations.json` نسخهٔ `0.14.0` ارائه شد. مسیرهای `GET /api/platform/role-grants?page=1` و `GET /api/platform/role-grants/{grantId}` برای نشست معتبر Platform Super Admin با MFA روی میزبان مشترک‌اند. هر صفحه حداکثر ۵۰ رکورد به ترتیب نزولی شروع اعتبار و شناسه دارد. قبل از پاسخ موفق، `PlatformRoleGrant.List` یا `PlatformRoleGrant.Read` در کلاس B ثبت می‌شود.
- وضعیت و بازه از `Iam_PlatformRoleGrant` خوانده می‌شوند. عامل و زمان تصمیم اعطا و لغو در دادهٔ فعلی شاهد قابل انتساب ندارند و `null` هستند. این برش Migration ندارد و گیت‌های عملیاتی ADR-083 برقرارند.
- Locked Restore و Release Build موفق شدند. منبع ممیزی بسته‌های NuGet در دسترس نبود (`NU1900/NU1905`). نتیجهٔ نهایی ۱۰۴ PASS، صفر FAIL و ۸ SQL SKIP در مجموعهٔ هدفمند شامل آزمون‌های مجوز و OpenAPI، و ۴۳ PASS، صفر FAIL و صفر SKIP در معماری بود. سه سناریوی `SqlPlatformRoleGrantDirectoryTests` در انتظار اجرای مالک‌اند.
- فرمان مالک در ریشهٔ مخزن با حساب `IC_Developer` برای `InsuranceClaims_Test` ‏`.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet'` است.

## راستی‌آزمایی SQL پس از تسک ۲۳

- SHA ‏`4f1218ff259ae031e182d539242cd07ee3643a2a` شامل دو GET خواندنی فهرست و جزئیات، فرافکنی وضعیت ذخیره‌شدهٔ IAM، فیلدهای تاریخی `null` و ممیزی کلاس B پیش از افشاست. قرارداد `organizations.json` نسخهٔ `0.14.0` است. سه سناریوی SQL تسک ۲۳ صفحه‌بندی و تاریخچه، دسترسی و ابطال، و شکست ممیزی را پوشش می‌دهند. گزارش مالک نتیجهٔ مجموعه را ارائه کرده و خروجی جداگانهٔ این سه آزمون در دسترس نیست.
- اجرای کامل مالک روی `lpc:localhost\SQLSERVER2019` و `InsuranceClaims_Test` با `IC_Developer` در ۳۹ دقیقه و ۶ ثانیه، **۹۳۱ PASS، ۱ FAIL و ۱ Browser SKIP** از ۹۳۳ آزمون داشت. Restore و Build موفق بودند. تنها شکست گزارش‌شده `SqlAuthenticationTests.PasswordAndCode_StartASession_ThatReachesOnlyItsOwnTenant` با HTTP 500 در GET پروندهٔ خودی بود.
- اجرای ایزولهٔ همان آزمون **۱ PASS و ۰ FAIL** و اجرای دوبارهٔ کل `SqlAuthenticationTests` **۴۱ PASS، ۰ FAIL و ۱ Browser SKIP** داشتند. علت HTTP 500 متناوب و زمان طولانی اجرای اولیه همچنان تأیید نشده است.

## تسک ۲۴ — حفاظت از سابقه هنگام تشخیص تکراری

- Checkpoint `4f1218ff259ae031e182d539242cd07ee3643a2a`. گردش مستقل ثبت مستقیم و تحویل بیمه‌گر در CASE پیاده نشده است. فعال‌سازی یک گردش قابل استفاده به اختیار مسئول مقصد برای پذیرش و رد، شاهد تصمیم پس از قطع رابطه و دامنهٔ جانشینی و رسید پس از خروج ثبت‌کننده (`Q-045/046/047`) وابسته است. برش جایگزین اجرایی P0-03 طبق FR-009/010، AC-006/077 و ADR-033/052/062 انجام شد.
- `POST /api/cases/{caseId}/duplicate` در `cases.json` نسخهٔ `0.8.0`، سابقهٔ نوبت ارزیابی یا درخواست خسارت را برای پرونده‌ای که قرار است از صف فعال خارج شود در همان تراکنش و زیر قفل پرونده می‌سنجد. در صورت وجود سابقه، `409 duplicate_history_requires_review` می‌دهد و گذار، پیوند، Audit موفق یا Outbox نمی‌نویسد. پروندهٔ اصلی می‌تواند سابقهٔ خودش را داشته باشد. تعیین تکلیف تعارض تحت Q-013 باقی است. Migration لازم نبود.
- Locked Restore و Release Build موفق شدند و هشدار دسترسی به ممیزی NuGet (`NU1900/NU1905`) ثبت شد. مجموعهٔ هدفمند شامل آزمون‌های مجوز، OpenAPI و مدل **۹۱ PASS / ۰ FAIL / ۱۹ SQL SKIP** و معماری **۴۳ PASS / ۰ FAIL / ۰ SKIP** داشت. فیلتر مالک پنج سناریوی `SqlReviewCommandTests` برای گذار عادی، جداسازی Tenant، سابقهٔ ارزیابی و خسارت، و رقابت با ساخت پیش‌نویس خسارت را روی `InsuranceClaims_Test` انتخاب می‌کند.
- مالک اجرای هدفمند SQL همین تحویل روی `lpc:localhost\SQLSERVER2019` و `InsuranceClaims_Test` را با **۵ PASS / ۰ FAIL / ۰ SKIP** گزارش کرد. Locked Restore و Release Build مالک نیز PASS بودند. HEAD و شاخهٔ مقصد در GitHub هر دو `bb43147b9b64780a123fff9a01a57ed278aedebc` بودند.

## تسک ۲۵ — مشاهدهٔ شخصی، ممیزی و ابطال دسترسی

- مبنا `bb43147b9b64780a123fff9a01a57ed278aedebc`. فهرست غیرخالی و جزئیات پروندهٔ شخصی پیش از پاسخ شاهد کلاس B با هویت حساب، Tenant و شناسهٔ منبع ثبت می‌کنند. مشاهدهٔ درخواست‌های مدرک این شاهد را زیر قفل پرونده ثبت می‌کند. ویرایش طرفین پیش از خواندن و جایگزینی ردیف‌ها همان قفل را می‌گیرد تا جایگزینی، لغو دسترسی و Audit در یک تراکنش بمانند. `cases.json` نسخهٔ `0.9.0`، FR-004/005/007/026/037، AC-002/004/084 و ADR-036/060/067/133. Migration لازم نبود.
- Q-055 و Q-050 برای فعال‌سازی پیوند واقعی و نمایندگی بازند. مالک باید رویهٔ مکتوب متخصص هویت و حقوق را برای مدارک و شواهد مستقل قابل قبول، مرجع رسمی احراز و اعتراض، رضایت و شرایط فرد کم‌سن یا فاقد امکان پیگیری، و دامنهٔ شخص/عملیات، مدت، تأیید و لغو اختیار نماینده تحویل دهد. برای پیوند مستقیم، راستی‌آزمای `IPersonalCaseEvidence` و اختیار صریح `Case.PersonalGrant.Manage` برای اپراتور یا کارگزار مجاز لازم‌اند. بازبینی پاسخ مدرک به `IDocumentRequestReviewEvidence` و بهره‌برداری حساس به تأیید حقوق و حریم خصوصی و وارسی امنیتی Q-057/Q-065 وابسته است. تحویل مستقل بیمه‌گر تابع Q-045/046/047 است.
- Locked Restore و Release Build موفق بودند. منبع ممیزی NuGet هشدار `NU1900/NU1905` داد. اجرای هدفمند Integration شامل Authorization و OpenAPI با **۲۲۵ PASS / ۰ FAIL / ۲۷ SQL SKIP** و معماری با **۴۳ PASS / ۰ FAIL / ۰ SKIP** تمام شد. بازآزمایی متمرکز بعد از Build نهایی **۵۲ PASS / ۰ FAIL / ۲۷ SQL SKIP** داشت. سناریوهای SQL انقضا، تغییر طرف و قطع مشاهده/ارسال بعد از لغو، جداسازی Tenant و منع افشا هنگام شکست Audit را با حساب `IC_Developer` روی `InsuranceClaims_Test` اجرا کنید.

```powershell
$env:IC_TEST_SQL = 'Server=lpc:localhost\SQLSERVER2019;Database=InsuranceClaims_Test;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5'
& 'C:\Program Files\dotnet\dotnet.exe' test --project tests/InsuranceClaims.Integration.Tests/InsuranceClaims.Integration.Tests.csproj -c Release --filter-class '*SqlPersonalAuthenticationTests' --filter-class '*SqlCasePartiesTests'
```

- روی SHA `4d05224f478b619964d9d6578797a6512a827c47`، مالک اجرای `SqlPersonalAuthenticationTests` و `SqlCasePartiesTests` را با **۲۷ PASS / ۰ FAIL / ۰ SKIP** گزارش کرد. پیاده‌سازی ممیزی مشاهده و قفل مشترک ابطال در همین SHA بررسی شد و HEAD با شاخهٔ مقصد در GitHub یکسان بود.

## تسک ۲۶ — شواهد ارزیابی و جایگاه بیمه‌نامهٔ درخواست خسارت

- مبنا `4d05224f478b619964d9d6578797a6512a827c47`. `assessments.json` نسخهٔ `0.2.0` شناسهٔ نسخهٔ دقیق پیوست پاکِ همان ارزیاب و تخصیص را در زمان ارسال ثبت می‌کند. ذخیره و ارسال صلاحیت جاری را بازسنجی می‌کنند و تأیید با پیوست فاقد نسخهٔ معتبر رد می‌شود. سابقهٔ خواندنی کارگزاری منشأ ارسال و بررسی و شاهد کلاس B دارد. برای گزارش ارسالی قدیمی با پیوست بدون نسخهٔ قطعی، بازگشت برای اصلاح و ارسال تازه لازم است. FR-015/026/049/050، AC-051 تا AC-054 و ADR-036/038/039.
- `claims.json` نسخهٔ `0.2.0` مسیر `PUT /api/cases/{caseId}/claims/{requestId}/policy-slot` را با `ClaimDraft.Manage`، CSRF و If-Match اضافه می‌کند. انتخاب به نسخهٔ پیش‌نویس یا اصلاح تعلق دارد و جایگاه حذف‌شده در آمادگی و ارسال رد می‌شود. تغییر بیمه‌نامه اعتبار پوشش ایجاد نمی‌کند. نسخهٔ قبل محفوظ است و جایگزین مستقل از انتخاب تازه شروع می‌کند. FR-011/017/051، AC-007/056/057 و ADR-018/041/042/063.
- `PinReportAttachmentVersions` و `AddClaimPolicySlot` ستون‌های nullable و قید شکل انتخاب را اضافه می‌کنند. Locked Restore و Release Build با هشدار دسترسی NuGet (`NU1900/NU1905`) PASS بودند. آزمون‌های هدفمند شامل مجوز، OpenAPI، انطباق مدل و تولید SQL رفت‌وبرگشت **۱۱۷ PASS / ۰ FAIL / ۳۲ SQL SKIP** و معماری **۴۳ PASS / ۰ FAIL / ۰ SKIP** داشتند.
- مالک برای Q-028 مرجع تأیید پوشش و نمونهٔ معتبر انتخاب بیمه‌نامه، قلم و دریافت‌کننده، قواعد هم‌پوشانی و اثبات منع مطالبهٔ تکراری را از متخصص پوشش بگیرد تا `IClaimReferralEvidence` متصل شود. Q-037 رویه، مرجع و شاهد مصوب برای اصلاح مؤثر بر تصمیم مالی قبلی یا اصلِ دارای پرداخت می‌خواهد. Q-063 نمونهٔ گزارش مصوب مالی/جانی، فیلدهای لازم، قواعد پیوست و معیار و مرجع احراز صلاحیت جانی می‌خواهد. عملیات وابسته تا دریافت شواهد بسته‌اند.

```powershell
$env:IC_TEST_SQL = 'Server=lpc:localhost\SQLSERVER2019;Database=InsuranceClaims_Test;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5'
& 'C:\Program Files\dotnet\dotnet.exe' test --project tests/InsuranceClaims.Integration.Tests/InsuranceClaims.Integration.Tests.csproj -c Release --filter-class '*SqlAssessmentTests' --filter-class '*SqlCasePartiesTests' --filter-class '*SqlClaimDraftTests'
```

- مالک اجرای سه مجموعهٔ SQL همین تحویل را روی `InsuranceClaims_Test` با **۳۲ PASS / ۰ FAIL / ۰ SKIP** گزارش کرد. SHA محلی و شاخهٔ مقصد GitHub هر دو `a51c972735f0891424a7aa90a7fd0239d34c60af` بودند.

## تسک ۲۷ — سابقهٔ مالی، یکتایی رسید و آمادگی تسویه

- مبنا `a51c972735f0891424a7aa90a7fd0239d34c60af`. `claims.json` نسخهٔ `0.3.0` مسیر خواندنی نسخه‌های مبلغ در `GET /api/cases/{caseId}/claims/{requestId}/approved-amount/history` را با مجوز مستقل مالی، نشست MFA، صفحه‌بندی نسخه‌ای و شاهد کلاس B ارائه می‌کند. سابقهٔ پرداخت نیز نسخهٔ مبنا، گیرنده، عامل و مراجع دقیق رسید و تغییر را برمی‌گرداند. FR-020/026/052/053، AC-058 تا AC-060 و ADR-043/063/067.
- خلاصهٔ مالی نسخهٔ جاری و موانع تعیین تکلیف را از همان ارزیابی فرمان تعیین تکلیف می‌گیرد. مبنای مبلغ یا گیرندهٔ ناسازگار حتی با ماندهٔ کل صفر، مانع تسویه و خاتمه است (`cases.json` نسخهٔ `0.10.0`). شناسهٔ تجاری اولین رسیدِ راستی‌آزمایی‌شده حتی در انتظار بررسی رزرو می‌شود و پرداخت معوق وارد جمع معتبر نمی‌شود. FR-021/053/054، AC-059/061/066/088 و ADR-063/067/133. Migration لازم نبود.
- Q-016/Q-051 به تصمیم مستقل بیمه‌گر دربارهٔ تخصیص قلم و سهم، شاهد اختیار تغییر پس از پرداخت، قواعد استمرار سهم، و رویهٔ هویت و استحقاق گیرنده و استثناها نیاز دارند. Q-017/Q-024 شواهد پاک‌سازی‌شدهٔ رفع کسری، مازاد و گیرندهٔ اشتباه، مرجع رسید و بدیل، دامنهٔ پرداخت‌کننده، برخورد شناسه، اختیار اصلاح/ابطال و تطبیق معوقه‌های قدیمی را می‌خواهند. Q-028 مرجع پوشش و قواعد هم‌پوشانی و Q-037 شاهد تصمیم دربارهٔ اصلاح مؤثر یا اصلِ دارای پرداخت را می‌خواهند. فعال‌سازی وابسته تا تأمین شاهد مصوب بسته است.
- Locked Restore و Release Build با هشدار `NU1900/NU1905` PASS بودند. مجموعهٔ هدفمند شامل سازگاری مالی، مجوز، OpenAPI و مدل EF **۱۲۰ PASS / ۰ FAIL / ۹ SQL SKIP** و معماری **۴۳ PASS / ۰ FAIL / ۰ SKIP** داشت. اجرای واقعی هدفمند با مالک در `IC_Developer` است.

```powershell
$env:IC_TEST_SQL = 'Server=lpc:localhost\SQLSERVER2019;Database=InsuranceClaims_Test;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5'
& 'C:\Program Files\dotnet\dotnet.exe' test --project tests/InsuranceClaims.Integration.Tests/InsuranceClaims.Integration.Tests.csproj -c Release --filter-class '*SqlClaimDraftTests' --filter-class '*SqlClaimReviewCycleTests' --filter-class '*SqlCaseReopenTests'
```

## تسک ۲۷‑R01 — اصلاح آزمون نسخهٔ پرداخت

- مالک روی `4dc338934ae8c026471317967468fe0d8da055af` نتیجهٔ **۸ PASS / ۱ FAIL / ۰ SKIP** را گزارش کرد. در خط ۲۳۲ آزمون `ResponseObjectionAndRevisionStayBoundToTheOriginalInsurerAndVersion`، ETag گزارش پرداخت تأییدنشده در هدر پیش‌فرض مانده بود و ETag درخواست دیگر به آن اضافه می‌شد. بازتولید مستقل HttpClient ارسال دو مقدار را تأیید کرد. ثبت پرداخت طبق قرارداد فقط یک If-Match معتبر می‌پذیرد.
- آزمون اکنون برای هر پرداخت If-Match و Idempotency-Key را روی خود درخواست می‌گذارد و رد ETag درخواست دیگر با `412 stale_version` را جداگانه می‌سنجد. انتظار `201` و بررسی بازپخش هم‌زمان حفظ شدند. کد اجرایی، OpenAPI و Migration تغییری ندارند.
- Locked Restore و Release Build با هشدار `NU1900/NU1905` پاس شدند. آزمون‌های هدفمند شامل مالی، مجوز و OpenAPI **۷۶ PASS / ۰ FAIL / ۹ SQL SKIP** و معماری **۴۳ PASS / ۰ FAIL / ۰ SKIP** داشتند. اجرای هدفمند SQL با همان فرمان بالا و حساب `IC_Developer` در انتظار مالک است.

- مالک اجرای هدفمند SQL تسک ۲۷‑R01 را روی `lpc:localhost\SQLSERVER2019` و `InsuranceClaims_Test` برای SHA ‏`4bcc129f792dd6d3c30659f4b7d5df7ff2ec53b7` در شاخهٔ `dev/backend-continuation` با **۹ PASS / ۰ FAIL / ۰ SKIP** تأیید کرد.

## تسک ۲۸ — بررسی مغایرت، لغو مستند و سابقهٔ خاتمه

- مبنا `4bcc129f792dd6d3c30659f4b7d5df7ff2ec53b7`. در `claims.json` نسخهٔ `0.4.0`، مسیر `POST .../payments/{paymentId}/discrepancies/{discrepancyId}/investigation` شروع بررسی داخلی را یک‌بار با مجوز جاری گزارش مغایرت، ETag و ممیزی ثبت می‌کند. مغایرت تا رفع معتبر در صف و موانع باقی می‌ماند. تاریخچه مرجع دقیق سند و نسخهٔ رفع، عامل و زمان بررسی را نمایش می‌دهد. FR-026/053/065، AC-060/080، ADR-055/067.
- `POST .../claims/{requestId}/disposition` با `outcome: "Cancelled"` لغوِ درخواست ارجاع‌شده را پس از احراز تازه و تأیید شاهد همان نسخه ثبت می‌کند. ماندهٔ مثبت، تاریخچهٔ پرداخت معتبر، اعتراض باز و مغایرت باز مانع لغو هستند. نسخه‌های اصل و پیوند جایگزین محفوظ‌اند. اصلاح و ارسال مجدد در صورت وجود تصمیم مالی یا سابقهٔ پرداخت معتبر به Q-037 ارجاع می‌شوند. FR-019/021/051/055، AC-013/057/063/067/088، ADR-042/055/063/067.
- `cases.json` نسخهٔ `0.11.0` آمادگی را زیر قفل پرونده می‌سنجد. خاتمهٔ دستی در همان تراکنش شناسهٔ شاهد و نسخه، وضعیت درخواست و تعیین تکلیف، مرجع تصمیم مبلغ و نسخهٔ جاری پرداخت‌ها را در سابقه ثبت می‌کند. بازگشایی فقط وضعیت پرونده را عوض می‌کند. Migration ‏`20261217165330_AddClaimDiscrepancyInvestigationsAndCancellation` جدول بررسی و قید نتیجهٔ لغو را اضافه می‌کند و در حضور سابقهٔ تازه، بازگشت طرح را رد می‌کند. FR-021/026/055، AC-015/016/063/064/066، ADR-045/063/067.
- برای Q-018 مالک از متخصص حقوق و خسارت مرجع صلاحیت‌دار، رویه، نمونهٔ پاک‌سازی‌شده و اثر رأی اعتراض را بگیرد. برای Q-019 مرجع و نمونهٔ شاهد معتبر برای انصراف، نبود پوشش یا مطالبه، لغو پس از ارجاع، رد و خاتمه بدون پرداخت یا درخواست لازم است. برای Q-037 تصمیم مرجع خسارت و مالی دربارهٔ اثر اصلاح بر تصمیم پیشین یا اصل دارای پرداخت لازم است. شواهد Q-016/017/024/028/051 طبق تسک ۲۷ بازند. مسیرهای مستند فعلی در سطح کارگزاری‌اند و اقدام سراسری حساس طبق ADR-027/067 به جریان ثبت هدف و ممیزی سراسری و شاهد بهره‌برداری Q-057 نیاز دارد.
- Locked Restore و Release Build با هشدار ممیزی NuGet ‏`NU1900/NU1905` موفق شدند. Integration هدفمند شامل سازگاری مالی، مجوز، OpenAPI و تولید SQL رفت‌وبرگشت Migration برابر **۲۱۰ PASS / ۰ FAIL / ۹ SQL SKIP** بود. معماری **۴۳ PASS / ۰ FAIL / ۰ SKIP** داشت. اجرای واقعی همین ۹ سناریوی SQL با مالک در حساب `IC_Developer` است.

```powershell
$env:IC_TEST_SQL = 'Server=lpc:localhost\SQLSERVER2019;Database=InsuranceClaims_Test;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5'
& 'C:\Program Files\dotnet\dotnet.exe' test --project tests/InsuranceClaims.Integration.Tests/InsuranceClaims.Integration.Tests.csproj -c Release --filter-class '*SqlClaimDraftTests' --filter-class '*SqlClaimReviewCycleTests' --filter-class '*SqlCaseReopenTests'
```

- مالک اجرای SQL تسک ۲۸ را روی `lpc:localhost\SQLSERVER2019` و `InsuranceClaims_Test` برای `223b2b1f2b341c10926d5e9241539d078cca61c2` با **۹ PASS / ۰ FAIL / ۰ SKIP** تأیید کرد.

## تسک ۲۹ — اعضای بیمه‌گر، جست‌وجوی گزارش و سابقهٔ برند

- مبنا `223b2b1f2b341c10926d5e9241539d078cca61c2`. `members.json` نسخهٔ `0.2.0` پنج عمل زیر `/api/insurer/members` را ارائه می‌دهد. مجوزهای `Member.Read`، `Member.Manage` و `Role.Assign` برای `InsuranceCompanyAdmin` فقط با اعطای صریح و قابل‌لغو در گردش موجود `delegations.json` نسخهٔ `0.2.0` مؤثرند. افزودن حساب موجود فقط نقش پایهٔ `InsuranceClaimsOperator` می‌دهد. اختیار عملیات خسارت اعطای مستقل دارد. تغییر نقش و غیرفعال‌سازی به CSRF، ETag و احراز تازهٔ مقید به عمل و `membershipId` نیاز دارند (`auth.json` نسخهٔ `0.12.0`). مشاهدهٔ اعضای بیمه‌گر ممیزی می‌شود. FR-026/027/035، AC-025/033/082/083، ADR-020/025/029/059.
- `reporting.json` نسخهٔ `0.2.0` فیلتر دقیق `id` را روی منابع مجاز گزارش‌های موجود اعمال می‌کند. شناسهٔ خارج از اختیار در سطر، شمارش و جمع همان نتیجهٔ جست‌وجوی بی‌نتیجه را دارد. نسخه‌های منتشرشدهٔ برند در لایهٔ ماندگاری فقط‌افزودنی‌اند. FR-056/060/061، AC-069/073/074، ADR-046/049/050/064. Migration ‏`20261217172027_ScopeInsurerMemberReceipts` رسید Idempotency سازمان بیمه‌گر را با دامنهٔ سازمان و عامل، بدون نسبت‌دادن Tenant کارگزاری، پشتیبانی می‌کند.
- Locked Restore و Release Build موفق با هشدارهای ممیزی NuGet ‏`NU1900/NU1905` بودند. آزمون‌های غیر SQL شامل Integration، مجوز، گزارش، تنظیمات، OpenAPI و تولید SQL رفت‌وبرگشت **۱۷۱ PASS / ۰ FAIL / ۰ SKIP** و معماری **۴۳ PASS / ۰ FAIL / ۰ SKIP** داشتند. چهار سناریوی SQL هدفمند در محیط توسعه Skip شدند و اجرای واقعی با مالک است.

### وضعیت Backend و ورودی‌های لازم برای تسک ۳۰

| وضعیت | مورد و ورودی لازم از مالک |
|---|---|
| پیاده‌سازی و راستی‌آزمایی‌شده | سناریوهای ۹گانهٔ P0-06 در تسک ۲۸ و سناریوهای گزارش‌شدهٔ تسک‌های ۲۴ تا ۲۷. شواهد مالک و SHA در همین handoff ثبت‌اند. |
| پیاده‌سازی‌شده، در انتظار SQL واقعی | ۴ سناریوی انتخابی اعضای بیمه‌گر، Idempotency اعضای کارگزاری، تفویض و جست‌وجوی مالی روی SHA تسک ۲۹. اجرا با `IC_Developer` و فرمان پایین. |
| پیاده‌سازی اجرایی باقی‌مانده | بسته‌بندی Release و آماده‌سازی اجرای smoke محیط مقصد طبق P0-07. اتصال گردش‌های وابسته پس از تحویل راستی‌آزماها و ورودی‌های مصوب انجام می‌شود. |
| در انتظار تصمیم مالک | Q-029/030 فهرست امکانات اختیاری، اثر خاموشی بر کار جاری و ضابطهٔ دارایی‌های برند. انواع خسارت، پوشش و الزام مدرک به کد، مالک، نسخهٔ مؤثر و قواعد اثر بر پروندهٔ جاری مصوب نیاز دارند. Q-053 جدول رخداد، گیرنده، منبع حق، کانال، متن کمینه و رفتار شکست. Q-054 نام و دانه‌بندی گزارش، فیلد، نقش، سقف و نمونهٔ استخراج و پوشاندن. Q-039/042/045/046/047/052/004 مرجع، حدود و مدت ادامهٔ موردی پس از تعلیق یا قطع رابطه، شرایط بازیابی، سقف تفویض و نمونهٔ تحویل در جریان. |
| در انتظار شاهد تخصصی | نامزدی مدیر نخست بیمه‌گر، تصمیم بازیابی و رابطهٔ معتبر برای `IInitialInsurerAdministratorEvidence`، `IOrganizationReactivationEvidence` و `IRelationshipApprovalEvidence`. Q-050/055/065 رویه و شاهد احراز رابطه، نمایندگی، کم‌سن و ابطال، و ارزیابی امنیتی شمارهٔ بازیافتی. Q-023/038/063 مرجع و نمونهٔ بازبینی مدرک و گزارش و صلاحیت جانی. Q-016/017/018/019/024/028/037/051 شواهد خسارت و مالی مندرج در تسک‌های ۲۶ تا ۲۸. Q-026/057 نظر حقوق و حریم خصوصی دربارهٔ هدف و نمای ممیزی، مبنای پردازش، افشا، مدت نگهداری، Legal Hold و حذف. |
| در انتظار اعتبارنامه یا ارائه‌دهندهٔ بیرونی | انتخاب مجاز و حساب آزمون برای `IOtpDelivery` و `ISmsGateway` همراه فرستنده، قالب تأییدشده، احراز مقصد و رسید تحویل. انتخاب `ICaptchaVerifier` همراه شناسهٔ سایت، کلید سرور و دامنه/عمل معتبر. انتخاب `IPrivateFileStore`، `IFileScanner` و حفاظت Key Ring همراه endpoint خصوصی، حداقل دسترسی، سیاست قرنطینه، شاهد اسکن و کلید قابل‌بازیابی. کلیدهای موجود `Authentication__OtpKey`، `Identity__PhoneProtectionKey`، `Neshan__SearchApiKey`، `Neshan__ReverseApiKey` و سقف `Neshan__RequestsPerDay` از secret store و تنظیم استقرار خوانده می‌شوند. SMS/CAPTCHA/فایل Vendor قطعی و کلید پیکربندی تولیدی مصوب ندارند. |
| در انتظار راستی‌آزمایی عملیاتی | SQL 2019 با سطح سازگاری 150 و `ConnectionStrings__InsuranceClaims` محدود، DNS/TLS/Proxy و `TenantRouting__SharedHosts`، `TenantRouting__PathBase`، `TenantRouting__ProxyHost` و `TenantRouting__TrustedProxies__0` حسب استقرار. سپس فعال‌سازی مجاز `Outbox__DispatchEnabled` با `IOutboxPublisher` و `IInAppNotificationPolicy` مصوب، گیت M7 و تمرین Restore ایزوله مطابق ADR-137 با فایل، کلید و سوابق. خروجی XLSX به تأیید نسخه و گراف Open XML SDK و PDF به شاهد Playwright .NET/Chromium، مجوز قلم و کیفیت فارسی طبق ADR-210/215 نیاز دارد. |

```powershell
$env:IC_TEST_SQL = 'Server=lpc:localhost\SQLSERVER2019;Database=InsuranceClaims_Test;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5'
& 'C:\Program Files\dotnet\dotnet.exe' test --project tests/InsuranceClaims.Integration.Tests/InsuranceClaims.Integration.Tests.csproj -c Release `
  --filter-method '*InsurerAppointmentRequiresVerifiedNominationAndBrandWritesStayInTheBrokerage' `
  --filter-method '*FinancialSummaryRequiresTheIndependentPermissionAndCountsOnlyCurrentValidPayments' `
  --filter-method '*AdditionRepeatedWithItsKey_AddsOnce_AndTheKeyWithOtherContentIsAConflict' `
  --filter-method '*OnlyAnExplicitCeilingAllowsDelegationAndItsRevocationTakesEffectInAnExistingSession'
```

## تسک ۲۹‑R01 — ابطال نشست هنگام غیرفعال‌سازی عضو بیمه‌گر

- مالک روی SHA ‏`b88a52243fa5492cf0c0682a9eb43c4057d965d2` در چهار سناریوی هدفمند SQL نتیجهٔ **۳ PASS / ۱ FAIL / ۰ SKIP** را گزارش کرد. در خط ۷۴۷ `SqlPlatformOrganizationTests`، درخواست `GET /api/auth/session` از نشست عضو غیرفعال‌شده به‌جای `401 authentication_required` پاسخ ۴۰۳ داد.
- غیرفعال‌سازی، عضویت و اعطای نقش را ثبت می‌کرد ولی نشست سازمانی روی میزبان مشترک فعال می‌ماند. احراز Cookie نشست را معتبر می‌دید و بازسنجی عضویت داخل `GET /api/auth/session` به `403 access_denied` می‌رسید. اصلاح، فقط نشست‌های فعال همان عضویت و سازمان بیمه‌گر را با دلیل `MembershipChanged` در تراکنش غیرفعال‌سازی و Audit عضو ابطال می‌کند. از آن پس Cookie نشست لغوشده در مرحلهٔ احراز رد می‌شود. نقش یا اختیار لغوشده با نشست معتبر همچنان در مرحلهٔ مجوز رد می‌شود. FR-035/045، AC-028/033/044 و ADR-059/082.
- `members.json` نسخهٔ `0.2.1` این رفتار را ثبت می‌کند. Migration لازم نیست. سناریوی SQL همان ۴ آزمون بالا است و بررسی می‌کند لغو نقش به‌تنهایی نشست را باطل نمی‌کند، هر دو نشست عضویت پیش از درخواست بعدی باطل‌اند، و تلاش تغییر با Cookie پیشین اثر و Audit موفق اضافه ایجاد نمی‌کند.
- Locked Restore و Release Build با هشدارهای ممیزی NuGet ‏`NU1900/NU1905` موفق شدند. آزمون‌های هدفمند احراز، مجوز، تفویض و OpenAPI **۲۵۴ PASS / ۰ FAIL / ۰ SKIP** و معماری **۴۳ PASS / ۰ FAIL / ۰ SKIP** داشتند. چهار سناریوی SQL **۴ SKIP** شدند و اجرای واقعی اصلاح در انتظار مالک است.

## تسک ۲۹‑R02 — تفکیک آدرس کلاینت‌های آزمون Fresh OTP

- مالک روی SHA ‏`c0b9a8b821fceab7897792513080ccec4ea77d9e` در همان چهار سناریوی SQL نتیجهٔ **۳ PASS / ۱ FAIL / ۰ SKIP** را گزارش کرد. سناریوی انتصاب بیمه‌گر از وارسی ۴۰۱ تسک ۲۹‑R01 گذشت. شکست تازه در `FreshCodeAsync` برای تعلیق بیمه‌گر در `POST /api/auth/fresh-action` بود. خط ۸۴۲، فراخوانی خط ۷۷۸، انتظار ۲۰۲ و پاسخ ۴۲۹. گزارش SQL کد Problem Details و هدر `Retry-After` را ارائه نکرد. شکست پیشین ۴۰۱/۴۰۳ روی SHA تسک ۲۹ در بخش بالا ثبت است.
- در آزمون، ورود مدیر پلتفرم ۲ درخواست، عملیات اولیه و سه اعطای او ۶ درخواست، و اعمال عضویت مدیر بیمه‌گر ۲ درخواست از همان آدرس loopback مصرف می‌کنند. Fresh OTP تعلیق درخواست یازدهم در پنجرهٔ ۶۰ ثانیه‌ای همان IP بود. آزمون HTTP این مسیر را با `429 rate_limited` و بدون `Retry-After` بازتولید می‌کند. کدهای موفق قبلی مصرف شده‌اند و ۲۹‑R01 فراخوانی OTP تازه‌ای اضافه نکرده است. `TestClock` زمان تجاری OTP را جابه‌جا می‌کند و پنجرهٔ محدودکنندهٔ HTTP از آن استفاده نمی‌کند.
- در میزبان آزمون، کلاینت مدیر بیمه‌گر با اتصال TCP از `127.0.0.2` درخواست می‌دهد و مدیر پلتفرم از `127.0.0.1`. هر دو از TLS و محدودکنندهٔ واقعی عبور می‌کنند. بررسی HTTP نشان می‌دهد پرشدن سهمیهٔ آدرس اول، درخواست آدرس دوم را از رسیدن به کنترل احراز بازنمی‌دارد. انتظار ۲۰۲، مصرف یک‌باره، احراز تازه، CSRF و وارسی‌های عضویت در سناریوی SQL برقرارند. تغییر اجرایی یا Migration لازم نبود. فرمان دقیق همان چهار آزمون در بخش تسک ۲۹ است.
- Locked Restore و Release Build با هشدار ممیزی NuGet ‏`NU1900/NU1905` موفق شدند. آزمون‌های هدفمند احراز، محدودیت نرخ، مجوز، اعضا، تفویض و OpenAPI **۲۵۵ PASS / ۰ FAIL / ۰ SKIP** و معماری **۴۳ PASS / ۰ FAIL / ۰ SKIP** داشتند. چهار سناریوی SQL در این محیط **۴ SKIP** شدند و اجرای واقعی اصلاح با مالک است.

- تأیید مالک برای شاخهٔ `dev/backend-continuation` و SHA ‏`94afb6e6f92bcfb216cf5f3c4824456cc84b7877` روی `lpc:localhost\SQLSERVER2019` و `InsuranceClaims_Test` دریافت شد. چهار سناریوی هدفمند تسک ۲۹ و اصلاحات آن **۴ PASS / ۰ FAIL / ۰ SKIP** شدند.

## تسک ۳۰ — سلامت، تحویل و آمادگی اتصال

- بر مبنای `94afb6e6f92bcfb216cf5f3c4824456cc84b7877`، قرارداد `health.json` نسخهٔ `1.0.0`، `GET /health/live` و `GET /health/ready` را زیر `PathBase` ثبت می‌کند. بررسی آمادگی مرجع نشست را در SQL می‌سنجد و وضعیت تجمیعی کم‌افشای پیکربندی را می‌دهد. لاگ خطای مدیریت‌شده به وضعیت، نوع و TraceId محدود و کنسول با JSON/UTC تنظیم شد.
- `script-database` اسکریپت idempotent ده مالک را آفلاین و به ترتیب وابستگی تولید می‌کند. Migration تازه لازم نبود. پردازش Outbox مهلت لغو ۱۵ ثانیه‌ای و ثبت شمار نتایج batch دارد و تحویل `Unknown` برای تطبیق باقی می‌ماند. اتصال نشان به `Neshan__Enabled=true` و کلیدهای معتبر و سقف مثبت نیاز دارد.
- [بستهٔ پنج‌بخشی ورودی مالک، تطبیق P0/P1 و دستورات SQL هدفمند](backend-task-30-owner-input.md) و [راهنمای Release، دامنه، پایش و Backup/Restore](../deployment-configuration.md) مسیر تحویل‌اند. انتخاب یا اتصال سرویس واقعی، سیاست‌های وابسته و شاهد عملیاتی M7 بازند. تسک ۳۱ آغاز نشده است.
- Locked Restore، Release Build و Publish با `NU1900/NU1905` موفق شدند. Integration هدفمند شامل Provider، مجوز، OpenAPI و سازگاری Migration **۴۴۸ PASS**، معماری **۴۳ PASS** و Setup **۴ PASS** داشتند. هر سه مجموعه **۰ FAIL / ۰ SKIP** داشتند. Smoke بستهٔ منتشرشده زیر `/insuranceclaims` پاسخ‌های `200 Healthy`، `503 Unhealthy` در فقدان DB و `200` قرارداد OpenAPI را دید. هش SHA256 اسکریپت ده‌مالکی `78408C77C179FF7D5BB103C08125A0BC5130CC86EF3EE9032A68E899D74D814A` است. اجرای واقعی ۱۹ سناریوی SQL با مالک است و اینجا ۱۹ مورد Skip شدند.

## تسک ۳۰‑R01 — تطبیق فهرست مستقل Migrationها

- مالک روی SHA تحویل تسک ۳۰، `bae14b437456fa1e28feedc782a149555b5ab661`، در `InsuranceClaims_Test` نتیجهٔ واقعی **۱۸ PASS / ۱ FAIL / ۰ SKIP** را گزارش کرد. آزمون `SqlSchemaTests.EveryOwner_RecordedExactlyItsMigrations` در خط ۳۲ با دیدن Migration معتبر تسک ۲۸، `20261217165330_AddClaimDiscrepancyInvestigationsAndCancellation`، در تاریخچهٔ `Clm_` شکست خورد. فهرست ثابت آزمون آن را نداشت.
- تطبیق آفلاین هر ده مالک، کسری دوم `20261217172027_ScopeInsurerMemberReceipts` در `Ops_` از تسک ۲۹ را پیدا کرد. هر دو نام به‌صراحت در `ExpectedSchema.Migrations` ثبت شدند. آزمون تازه ترتیب و عضویت همان فهرست را با متادیتای EF برای ده مالک مقایسه می‌کند. فایل Migration، Snapshot و تاریخچهٔ SQL دست‌نخورده‌اند.
- Locked Restore و Release Build با هشدارهای `NU1900/NU1905` موفق شدند. Schema Model و تطبیق فهرست **۴۹ PASS / ۰ FAIL / ۰ SKIP** و معماری **۴۳ PASS / ۰ FAIL / ۰ SKIP** داشتند. اجرای اصلاح روی SQL با مالک است. فرمان بخش D بستهٔ تسک ۳۰ را با `--filter-not-method '*Migrations_CanBeRevertedAndAppliedAgain'` اجرا کند تا آزمون برگرداندن و بازسازی جدول‌ها از ۱۸ سناریوی هدفمند حذف شود. کشف همین ۱۸ سناریو بدون اتصال به SQL تأیید شد.

- مالک نتیجهٔ اجرای واقعی پس از اصلاح را روی SHA ‏`b0c9fd5dcd36570baf4f3933c42a7d422a050b87` و `InsuranceClaims_Test` با **۱۸ PASS / ۰ FAIL / ۰ SKIP** تأیید کرد. آزمون rollback/reapply عمداً از این اجرای هدفمند خارج بود. SHA محلی و Remote در تحویل ۳۰‑R01 تطبیق داشتند.

## تسک ۳۱ — نامزد Freeze Backend

- مبنای ورود `b0c9fd5dcd36570baf4f3933c42a7d422a050b87` و SHA نهایی کد و آزمون `83ff5f7ae22adb9a23421dcd93ccb135435331e7` روی شاخهٔ `dev/backend-continuation` هستند. تطبیق P0/P1، موجودی قراردادهای فعال، سیاست اتصال، گردش نقش‌ها و ورودی‌های مالک در [تحویل Backend به Frontend](backend-to-frontend.md) ثبت شده‌اند. ثبت مستقیم بیمه‌گر، آغاز پرونده از حساب شخصی و سایر موارد وابسته در همان ماتریس بازند. وضعیت `Backend Freeze Candidate` است.
- تولید SQL برای رفت‌وبرگشت کامل هر ده مالک به آزمون آفلاین اضافه شد. اسکریپت پذیرش، Playwright را فقط با `-Browser` فعال می‌کند و دستور Skip به همان مسیر اشاره می‌کند. قرارداد API، کد تولید، Migration و Snapshot تغییری ندارند.
- Locked Restore در Sandbox با `NU1900` در دریافت `https://data.nuget.org/v3/index.json` و `NU1905` برای نرسیدن دادهٔ آسیب‌پذیری موفق شد. Locked Restore دوباره با دسترسی شبکه و Release Build با صفر هشدار و خطا گذشتند. گزارش `dotnet list InsuranceClaims.slnx package --vulnerable --include-transitive --no-restore --format json` با همان منبع رسمی هیچ موردی در گراف قفل‌شدهٔ بررسی‌شده گزارش نکرد. تنظیمات ممیزی و هشدارها حفظ شدند. [NuGet Audit](https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages)
- مجموعهٔ Integration **۶۲۸ PASS / ۰ FAIL / ۳۵۹ SKIP** داشت. علت Skipها ۳۵۸ مورد SQL غیرفعال و یک Playwright اختیاری بود. معماری **۴۳ PASS** و Setup **۴ PASS**، هر دو با صفر FAIL و SKIP، گذشتند. بازاجرای هدفمند Schema Model و OpenAPI نیز **۶۵ PASS / ۰ FAIL / ۰ SKIP** داشت و در شمار Integration تکراری است. هم‌خوانی ده Snapshot و فهرست مستقل Migration، تولید آفلاین Up/Down و قراردادهای فعال تأیید شد. `--list-tests` حضور آزمون rollback/reapply را در مجموعهٔ کامل تأیید کرد.
- طبق گزارش مالک، پیش‌تر HTTP `500` گذرا در اجرای SQL دیده شد و بازاجرای همان آزمون به‌تنهایی و بازاجرای کلاس احراز هویت موفق بودند. شناسهٔ دقیق آزمون و Trace ID در شواهد تحویلی موجود نیستند. مالک تأیید کرد این خطا در مجموعهٔ کامل نامزد تکرار نشد.

```powershell
.\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot 'C:\Program Files\dotnet'
```

## تسک ۳۱‑R01 — پذیرش SQL و راه‌اندازی Playwright

- مالک اجرای کامل SQL روی SHA ‏`83e56e874cdaa70b579d94ef337dc9f953c7b7d9` را روی `lpc:localhost\SQLSERVER2019`، پایگاه `InsuranceClaims_Test` و حساب `IC_Developer` تأیید کرد. از ۹۸۷ آزمون در ۱۳ دقیقه و ۴۴ ثانیه، **۹۸۶ PASS / ۰ FAIL / ۱ SKIP مورد انتظار Playwright** ثبت شد. آزمون rollback/reapply در مجموعهٔ کامل اجرا شد و HTTP `500` گذرا تکرار نشد.
- اجرای جداگانهٔ `BrowserCompletesTheCaseJourneyAcrossTwoMemberships` با Node.js ‏`26.13.0` و خروجی Release در فراخوان خط ۱۲۳ `SqlBrowserJourney.cs` به جای exit `0` با exit `1` و `MODULE_NOT_FOUND` برای `playwright` متوقف شد. وابستگی npm در پروژهٔ آزمون ثبت نشده بود. manifest و lockfile نسخهٔ ثابت `1.61.0` در ریشهٔ پروژهٔ آزمون قرار گرفتند تا Node آن را هم از منبع و هم از `bin/Release/net10.0/Browser` پیدا کند. `-Browser` پیش از اتصال SQL، Node و راه‌اندازی مرورگر را بررسی می‌کند. مسیر پیش‌فرض Chromium ثابت Playwright و انتخاب صریح Chrome نصب‌شده با `IC_TEST_CHROME` است.
- `npm ci` با صفر مورد در ممیزی npm، Release Build با صفر هشدار و خطا، **۱۲۹ PASS / ۰ FAIL / ۰ SKIP** در Integration هدفمند و **۴۳ PASS / ۰ FAIL / ۰ SKIP** در معماری تأیید شدند. دانلود Chromium ثابت در محیط اجرا با `403` و پیام محدودیت منطقه‌ای CDN روبه‌رو شد. اجرای واقعی headless با Chrome نصب‌شدهٔ `158.0.8127.108` و Playwright `1.61.0` از منبع و خروجی Release بدون SQL موفق بود. هر دو تشخیص نبود بسته و نبود مرورگر با exit `1` بررسی شدند.
- اجرای SQL-backed مرورگر با مالک و دستورهای [راه‌اندازی و اجرای مرورگر](backend-to-frontend.md#آمادهسازی-و-اجرای-مرورگر-توسط-مالک) باقی است. اصلاح به زیرساخت آزمون محدود بود و شاهد موفق SQL روی SHA بالا معتبر است. تصمیم نهایی Freeze و گیت‌های کسب‌وکار، E2E و بهره‌برداری در تحویل ثبت شده‌اند.

## تسک ۳۱‑R02 — جداسازی چرخهٔ آزمون مرورگر

- پس از نصب Playwright `1.61.0` و ممیزی npm با صفر مورد، مالک با Node.js `26.13.0` و مرورگر نصب‌شدهٔ گزارش‌شده با عنوان `Chromium 158.0.8127.108` اجرا کرد. عرض ۱۲۸۰ عضویت‌های A و B، OTP، برند، Home، ایجاد/ویرایش/ثبت، بارگذاری/دریافت HTTPS، مجوز و جداسازی Tenant، RTL و خروج را گذراند. در عرض ۳۶۰، انتظار `401` با `429` و خروج پردازهٔ مرورگر `1` مواجه شد.
- ترتیب درخواست‌ها و بازتولید غیر SQL، اولین `POST /api/auth/staff/otp` با کد اشتباه برای عضویت A در عرض ۳۶۰ را مشخص کرد. دو عضویت دسکتاپ هرکدام دو درخواست ورود و دو OTP روی `127.0.0.1` ارسال کردند. دو درخواست ورود موبایل سهمیهٔ ۱۰ درخواست در ۶۰ ثانیهٔ همان میزبان را پر کردند. درخواست یازدهم `429 rate_limited` شد، در حالی که پاسخ کنترل OTP باید `401 otp_rejected` باشد. وارسی ناشناس `GET /api/cases` همچنان `401 authentication_required` داد. پیشبرد `TestClock` فاصلهٔ صدور OTP را می‌سنجد و همان‌طور که در ۲۹‑R02 ثبت شد، پنجرهٔ HTTP را جابه‌جا نمی‌کند.
- هر عرض اکنون میزبان HTTPS، حساب/دو Tenant و پوشهٔ فایل و پردازهٔ مرورگر مستقل دارد. هر سفر هشت درخواست مشمول محدودیت دارد. در هر عرض دو OTP تحویل می‌شوند و احراز، دریافت فایل، جداسازی Tenant، خروج و بررسی RTL برقرارند. در شکست HTTP، گزارش عرض، عملیات، وضعیت و کد کنترل‌شدهٔ Problem Details را ثبت می‌کند. سقف تولید، تنظیمات TLS/CSRF و کد برنامه تغییری ندارند.
- Release Build و بررسی نحو Node موفق شدند. احراز، محدودیت نرخ، مجوز و Host **۱۲۴ PASS / ۰ FAIL / ۰ SKIP** و معماری **۴۳ PASS / ۰ FAIL / ۰ SKIP** داشتند. `browser:check` از منبع و خروجی Release با همان مرورگر نصب‌شده موفق شد و انتخاب آزمون در Runner دقیقاً یک سناریو را برگرداند. اجرای کامل سفر مرورگر با SQL روی SHA اصلاح با مالک است. شاهد ۹۸۶ PASS مربوط به Backend پابرجاست و اجرای دوبارهٔ کل SQL برای این برش لازم نبود. [فرمان مرورگر](backend-to-frontend.md#آمادهسازی-و-اجرای-مرورگر-توسط-مالک)

## V1-F04-UX06 — مدیر سراسری، حساب کارکنان و پراکسی — ۲۰۲۶-۱۲-۲۴

- مبنا `1bcc630`. تصمیم‌ها در [ADR-258](../adr/ADR-258-staff-provisioning.md) و دستور اجرا در [SERVER_TEAM_HANDOFF.md](../../SERVER_TEAM_HANDOFF.md) بندهای ۵-۴، ۵-۵ و ۶-۲ است.
- قرارداد: `members.json` 0.3.0 (`POST …/members/accounts`، `POST …/members/{id}/password-reset`، `canResetPassword`) و `auth.json` 0.14.0 (`passwordChangeRequired` و `POST /api/auth/staff/password`). غیرفعال کردن عضو کارگزاری اکنون نشست‌ها را هم می‌بندد، پس درخواست بعدی او ۴۰۱ است.
- Migration: `20261224090000_AddTemporaryStaffPassword`، یک ستون اختیاری در `Iam_StaffCredential`.
- آزمون روی LocalDB: Integration ‏۱۱۳۷ PASS و ۵ FAIL وابسته به حساب `IC_Developer`، چهار سفر Chrome موفق، معماری ۴۳ و Setup ‏۴. مالک `Test-V1Candidate.ps1` را روی `1b0bed2cc1c272452a6dff57038860b336b2c6e0` با `IC_Developer` و SQL Server 2019 اجرا کرد: Integration ‏۱۱۴۲ از ۱۱۴۲ و هر چهار سفر مرورگر PASS. Staging اجرا نشد. پیامک و CAPTCHA واقعی آزموده نشده‌اند.

## `ui/refresh` فاز ۴ — کد ورود، تعداد کل و دو کمبود — ۲۰۲۶-۱۲-۲۶

- تصمیم‌ها در [ADR-260](../adr/ADR-260-another-sign-in-code.md) و رفتار برای تیم سرور در [SERVER_TEAM_HANDOFF.md](../../SERVER_TEAM_HANDOFF.md) بندهای ۷-۸ و ۷-۹. بدون Migration.
- قرارداد، فقط افزودنی: `auth.json` 0.15.0 (`ResendStaffCode`، `resendAt`، `maskedPhone`، `Retry-After`)، `cases.json` 0.14.0 (`total`)، `intakes.json` 0.2.0 (`ReceivedIntakeSummary`)، `reporting.json` 0.4.0 (`caseId`).
- سقف سه کد در ده دقیقه برای ورود شخصی هم اجرا می‌شود. این رفتار تازه است.
- یک آزمون موجود تغییر کرد: پاسخ ورود شخصی پیش‌تر دقیقاً `expiresAt` داشت و اکنون دقیقاً `expiresAt` و `resendAt` دارد. سخت‌گیری همان است.
- آزمون: Integration ‏۱۲۰۲، ‏۱۱۹۷ موفق و همان ۵ شکست محیطی `SqlEnvironmentTests` روی LocalDB. پنج قاعده در نسخه‌ای موقت عمداً شکسته شد و آزمون مربوط به هر کدام شکست خورد. SQL Server 2019 اجرا نشده است.

## محل اتصال کاوه‌نگار ـ ۲۰۲۶-۱۲-۲۶

- کد ارسال را تیم سرور می‌نویسد. تنظیم‌ها در `Providers:Kavenegar` و تنها محل ثبت `KavenegarSenders.Register` است. رابط تازه‌ای اضافه نشد: `IOtpTransport` و `ISmsGateway` از قبل بودند. راهنما در [SERVER_TEAM_HANDOFF.md](../../SERVER_TEAM_HANDOFF.md) بندهای ۴-۳، ۷-۱ و ۷-۲.
- `Enabled=true` بدون کد ارسال یا با تنظیم ناقص، جلوی شروع را می‌گیرد. بدون Migration و بدون تغییر قرارداد API.
- آزمون: ۱۸۷ آزمون مرتبط PASS (۱۴۰ Integration بدون SQL، ۴۳ Architecture، ۴ Setup). آزمون‌های SQL و مرورگر دوباره اجرا نشدند. SHA همان commit این بخش است.

## CAPTCHA داخلی ـ ۲۰۲۶-۱۲-۲۶

- تصمیم‌ها در [ADR-261](../adr/ADR-261-built-in-captcha.md) و رفتار برای تیم سرور در [SERVER_TEAM_HANDOFF.md](../../SERVER_TEAM_HANDOFF.md) بند ۷-۳. بدون Migration و بدون تنظیم.
- قرارداد، فقط افزودنی: `auth.json` 0.16.0 با `CreateCaptcha` (`POST /api/auth/staff/captcha`). پاسخ ۲۰۴ یعنی ارائه‌دهندهٔ بیرونی یا جانشین توسعه فعال است و فرم مانند قبل کار می‌کند.
- چهار انتظار در آزمون‌های موجود عوض شد، چون CAPTCHA دیگر «پیکربندی‌نشده» نیست. سفر مرورگر با SQL اکنون پرسش واقعی را حل می‌کند.
- آزمون‌های مرتبط PASS: Client ‏۲۵۴، Architecture و Setup ‏۴۷، Integration بدون SQL ‏۲۱۳، با SQL ‏۱۳۱، مرورگر ۶ و سفر SQL در ریشه و زیر مسیر. SQL Server 2019 اجرا نشده است. SHA همان commit این بخش است.
- اصلاح پس از اجرای مالک روی `8d0c91f`: `POST /api/auth/staff/captcha` عمداً بی‌نام است و سقف خودش را دارد. فهرست مجوزها آن را گرفت و آزمون تازه‌ای می‌خواهد که هر تغییر بی‌نام سقف داشته باشد. رقابت در `ui-foundation.mjs` با تأخیر ساختگی بازتولید و رفع شد. پروفایل F5 برای Host اضافه شد.

## هویت خودرو، صفحه‌بندی پیوست‌ها و روز ایران ـ ۲۰۲۶-۱۲-۲۶

- **خودرو** — پیش‌تر هر ذخیره همهٔ خودروها را با `VehicleId` تازه بازمی‌ساخت و راننده روی هر خودرویی می‌ماند که به جای قبلی می‌آمد. اکنون خودرویی که با `vehicleId` فرستاده شود همان خودرو است و پیوند طرف‌ها با آن جابه‌جا می‌شود. حذف خودروی وصل‌شده `409 party_vehicle_missing` است. درخواستی که هیچ `vehicleId` ندارد فقط مدل یکسان در جای یکسان را همان خودرو می‌گیرد. هر تغییر، شناسهٔ خودروها و جای طرف‌ها را پیش و پس از تغییر در تاریخچه نگه می‌دارد.
- **اقلام آسیب** — جابه‌جایی آن‌ها از راه API بازتولید نشد. ارزیابی فقط پس از تأیید بررسی آغاز می‌شود و همان تأیید، تغییر خودروها را می‌بندد (`registration_already_reviewed`). آزمونی این قاعده را نگه می‌دارد.
- **پیوست‌ها** — فهرست پرونده و فهرست ارزیاب `offset`، `limit`، `nextOffset` و `total` دارند. بدون پارامتر، مانند قبل حداکثر ۱۰۰ مورد می‌آید.
- **تاریخ** — مرز روز در جست‌وجوی پرونده و بازهٔ گزارش‌ها ساعت ۰۰:۰۰ ایران (UTC+03:30) است. زمان‌های پاسخ همچنان UTC هستند. ستون زمان در فایل Excel و PDF هنوز «به وقت جهانی» است، چون قالب `StatusDatesMaskedIdValidPayment.v1` تأییدشده است و تغییر آن تصمیم مالک می‌خواهد.
- قرارداد: `cases.json` 0.15.0، `assessments.json` 0.6.0 و `reporting.json` 0.5.0. بدون Migration و بدون تغییر مجوز.
- آزمون روی LocalDB: Integration ‏۱۲۶۳، ‏۱۲۵۶ موفق، ۲ رد از اجرا (`BrowserTlsTests`) و همان ۵ شکست محیطی `SqlEnvironmentTests`. Client ‏۲۶۴، Architecture ‏۴۳ و Setup ‏۴ موفق. دو سفر مرورگر با SQL فقط در ریشه اجرا شدند. SQL Server 2019 با `IC_Developer` اجرا نشده است. SHA همان commit این بخش است.
