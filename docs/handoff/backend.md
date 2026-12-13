# Backend handoff — عاطفه

## نقطه شروع (از گزارش‌های در دسترس)
- زیرساخت IAM/ORG/CASE/DOC/AUD موجود است؛ Git واقعی مقدم بر ZIP. طبق START-HERE در ZIP، API اعضا و CSP به phase-06-backend رسیده‌اند (`b73cd91`)، در فایل HANDOFF قدیمی‌تر هنوز feat/backend-members بدون commit توصیف شده بود. عاطفه آخرین SHA و کار جدید خود را اعلام کند.
- قرارداد `src/Web/InsuranceClaims.Host/wwwroot/openapi/members.json`: GET list/detail، POST افزودن حساب موجود، PUT roles، POST deactivate. نقش Broker/Operator/Assessor؛ ادمین از این مسیر تغییر نمی‌کند. CSRF، Idempotency-Key، ETag/If-Match، 412. ساخت حساب واقعی/دعوت، reactivation و تفویض مدیر هنوز نیازمند احراز/تصمیم مرتبط. فرمان‌های Dev ایجاد حساب و Grant موجودند.
- ZIP کد UI ea4f6a3 + اسناد مقصد است، نه Merge. 438 non-SQL PASS، 240 SQL Skip در اجرای بعدی Codex؛ اجرای تجمیعی مالک سه exit=1. علت دقیق معلوم نیست. تست SQL 516/516 مربوط به اجرای قبلی اعضاست، نه این نسخه.
- سقف 10 خودرو در رابط/API/EF گزارش شده؛ سقف V1 دو خودرو و دو راننده. Backend و قرارداد و validation همه مسیرهای ثبت/ویرایش/submit و پیش‌نویس‌های قدیمی را اصلاح کند؛ مدل توسعه‌پذیر و عدم حذف داده حفظ شود.
- ASM/CLM در ZIP اسکلت بودند؛ قبل از ساخت، GitHub تازه را بررسی کن. کار بعدی: P0-02/03/04/05/06 به ترتیب، API First؛ قرارداد هر قابلیت را از کد و قواعد PRD و state machines استخراج و Push کن. P1 نیز در صورت فرصت و ثبت ناتمام‌ها.

## قراردادهای آماده (۲۰۲۶-۱۲-۱۲) — برای علی
CR-02 تا CR-05 پیاده شده‌اند (`API_READY`)؛ بقیه هنوز پاسخ واقعی ندارند. نقش، DTO، کدهای خطا و مثال ساختگی هر مورد در `src/Web/InsuranceClaims.Host/wwwroot/openapi/cases.json` است (`x-status`, `x-roles`, `x-permission`).

| ID | مسیر | OpenAPI | وضعیت | نکته برای علی |
|---|---|---|---|---|
| CR-01 | `GET /api/cases?state=&reviewReadiness=` | cases.json | CONTRACT_READY | فیلترها اختیاری‌اند. سرور هنوز آن‌ها را نادیده می‌گیرد. |
| CR-02 | `GET /api/cases/{caseId}/parties` | cases.json | API_READY | ETag همان ETag پرونده است. Broker، Operator. |
| CR-03 | `PUT /api/cases/{caseId}/parties` | cases.json | API_READY | کل فهرست جایگزین می‌شود؛ partyId موجود را پس بفرست. پس از موفقیت ETag پرونده عوض می‌شود. |
| CR-04 | `GET /api/cases/{caseId}/insurance-policies` | cases.json | API_READY | حداکثر ۴ جایگاه (طرف × پوشش). |
| CR-05 | `PUT /api/cases/{caseId}/insurance-policies` | cases.json | API_READY | همه فیلدها جز side و coverage اختیاری. If-Match پرونده. |
| CR-06 | `GET /api/cases/{caseId}/duplicate-candidates` | cases.json | CONTRACT_READY | فقط سرنخ؛ چیزی تغییر نمی‌کند. |
| CR-07 | `POST /api/cases/{caseId}/duplicate` | cases.json | CONTRACT_READY | فقط Broker. Open → Duplicate (مقدار موجود). |
| CR-08 | `GET /api/cases/{caseId}/review` | cases.json | CONTRACT_READY | آمادگی، جدا از state. |
| CR-09 | `POST /api/cases/{caseId}/review/confirm` | cases.json | CONTRACT_READY | فقط Operator. بدون یادداشت، {} بفرست. |
| CR-10 | `GET /api/cases/{caseId}/document-requests` | cases.json | CONTRACT_READY | Broker، Operator. |
| CR-11 | `POST /api/cases/{caseId}/document-requests` | cases.json | CONTRACT_READY | Idempotency-Key. پیامی برای کسی ارسال نمی‌شود. |
| CR-12 | `GET /api/cases/{caseId}/document-requests/{requestId}` | cases.json | CONTRACT_READY | ETag خود درخواست. |
| CR-13 | `POST /api/cases/{caseId}/document-requests/{requestId}/cancel` | cases.json | CONTRACT_READY | If-Match درخواست، نه پرونده. دلیل لازم است. |

- فیلدهای اختیاری تازه در `Case`: `reviewReadiness` و `duplicateOfCaseId` (فعلاً برگردانده نمی‌شوند). هیچ ورودی اجباری به درخواست‌های قبلی و مقدار تازه‌ای به `state` اضافه نشده.
- کدهای تازه: `case_not_editable`، `case_not_open`، `duplicate_target_unavailable`، `review_already_confirmed`، `document_request_not_open`.

### برش ۱: طرفین و بیمه‌نامه (CR-02 تا CR-05)
- تست غیر SQL: کل ۷۴۴، موفق ۴۸۵، ناموفق ۰، رد‌شده ۲۵۹. Build نسخه Release بدون هشدار؛ restore قفل‌شده موفق.
- **تست SQL: NOT RUN.** ۱۳ مورد تازه در `SqlCasePartiesTests` و Migrationها هنوز روی SQL Server اجرا نشده‌اند.
- Migration: `AddCasePartiesAndPolicies` (سه جدول تازه) و `GrantCaseUpdateDetails` (فقط داده: نقش‌هایی که `Case.UpdateDraft` دارند `Case.UpdateDetails` می‌گیرند). قبل از استفاده، `migrate-database` لازم است.
- Migration داده‌ی `GrantCaseUpdateDetails` که `Case.UpdateDetails` را می‌دهد **هیچ رکورد ممیزی نمی‌نویسد**.
- `Case.UpdateDetails` مثل `Case.UpdateDraft` ورود دوعاملی نمی‌خواهد.
- برای علی: اگر بعداً تعداد خودروها کم شود، `vehiclePosition` ذخیره‌شده خودبه‌خود عوض نمی‌شود و ذخیره بعدی طرفین آن را نمی‌پذیرد.

### فرض‌های قرارداد که هنوز تأیید نشده‌اند
1. داده شخصی طرف فقط نام و موبایل (هر دو اختیاری)؛ کد ملی، گواهینامه و اطلاعات پزشکی گرفته نمی‌شود.
2. پوشاندن موبایل و شماره بیمه‌نامه (ADR-016): فعلاً Broker و Operator مقدار کامل می‌بینند.
3. `insurerName` متن آزاد است؛ فهرست بیمه‌گرها هنوز وجود ندارد.
4. معیار سرنخ تکراری (Q-013): موبایل، زمان حادثه، مدل خودرو. اصلاح تشخیص تکراری در این قرارداد نیست.
5. درخواست مدرک باز، مانع تأیید آمادگی نیست. تغییر بعدی داده، آمادگی را لغو نمی‌کند. لغو آمادگی مسیر ندارد.
6. لغو درخواست مدرک برای Broker و Operator (Q-023)؛ پاسخ و پذیرش مدرک و دسترسی طرف پرونده بعداً.

### نکته پیاده‌سازی (Backend)
مجوزهای تازه `Case.UpdateDetails`، `Case.ConfirmReview`، `Case.ResolveDuplicate`، `DocumentRequest.Read`، `DocumentRequest.Manage` به `RoleDefinitions` اضافه می‌خواهد و نقش‌های داده‌شده قبلی باید دوباره Grant شوند. طرفین و بیمه‌نامه Migration می‌خواهند. با پیاده‌سازی هر عملیات، `x-status` آن حذف شود (تست مراقب است).

## گزارش جاری (عاطفه پس از هر برش جایگزین کند)
- Branch / SHA: نیازمند احراز
- Capability: P0-02/03 — اول قرارداد، بعد اجرا
- Contract file + endpoints + DTO/sample + permission/state/error: در انتظار
- Migration / setup / test fixture: در انتظار
- Build / tests PASS FAIL SKIP / SQL target: در انتظار
- Blocker / next step / message to Ali: در انتظار
