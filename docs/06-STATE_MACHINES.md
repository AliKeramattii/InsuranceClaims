# وضعیت‌ها و گذارهای مفهومی V1

Active، Suspended و Inactive سازمان و وضعیت اشتراک از چرخه‌ها مستقل‌اند. تعلیق تجاری یا قطع رابطه، ثبت و ارجاع تازه وابسته را متوقف می‌کند. تعلیق امنیتی اختیار مشکوک را در عمل بعدی قطع می‌کند. مسئول انسانی دارای اختیار، کار جاری را با دلیل، دامنه و مدت بررسی می‌کند. علت و سوابق باقی می‌مانند. ADR-028، ADR-051، Q-039، Q-045، Q-052، AC-076.

نام‌ها برای تحلیل‌اند. Backend در هر ردیف وضعیت جاری، اختیار، Tenant، منبع و پیش‌شرط را در لحظه اثر می‌سنجد. Platform Super Admin طبق ADR-027 تمام عملیات معتبر انسانی را با نشست و MFA معتبر، احراز تازه در عمل حساس و هویت واقعی انجام می‌دهد. رویداد Backend در اختیار مستقیم کاربر نیست. شکست تغییر معتبر تولید نمی‌کند و رخداد رد در موارد ممیزی‌پذیر ثبت می‌شود. هر رخداد موفق بازیگر، زمان، منبع و نسخه یا اثر مربوط را حفظ می‌کند. Mermaid ردیف‌های همین جداول را با شماره سطر هر بخش نشان می‌دهد.

## پرونده تصادف

Draft در این نمودار رکورد ثبت است. وضعیت عملیاتی داخل Open تابع تصمیم و اختیار مربوط است. اصلاح معتبر داده الزامی، وضعیت مالکیت و پرونده را تغییر نمی‌دهد.

```mermaid
stateDiagram-v2
    state "پیش‌نویس ثبت" as Draft
    state "ثبت نهایی و رسیدگی باز" as Open
    state "اختلاف مقصد" as DestinationReview
    state "تکراری مرتبط با اصل" as Duplicate
    state "ثبت لغوشده" as Cancelled
    state "مختومه" as Closed
    [*] --> Draft: 1
    Draft --> Open: 2
    Draft --> Cancelled: 3
    Open --> DestinationReview: 4
    DestinationReview --> Open: 5
    DestinationReview --> Cancelled: 6
    Open --> Cancelled: 7
    Open --> Duplicate: 8
    Duplicate --> Open: 9
    Open --> Closed: 10
    Closed --> Open: 11
    Open --> Open: 12
```

| ردیف | مبدأ | مقصد | بازیگر | اختیار لازم | پیش‌شرط | اثر | رخداد ممیزی | شرط شکست | معیار پذیرش |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | [*] | Draft | ثبت‌کننده مجاز | StartCaseRegistration | مقصد مشخص در مسیر اختصاصی یا انتخاب عمومی | ذخیره پیش‌نویس بدون ایجاد مجوز پرونده | CaseDraftCreated | مقصد یا اختیار نامعتبر | AC-001، AC-086 |
| 2 | Draft | Open | ثبت‌کننده مجاز | RegisterCase | همه داده‌های ADR-056، اختیار مقصد و رابطه فعال در ثبت بیمه‌گر | ایجاد مالکیت ثابت و تحویل در انتظار برای ثبت مستقیم | CaseRegistered | داده الزامی غایب، آینده یا غیرمعتبر و رابطه نامعتبر | AC-001، AC-031، AC-086، AC-087 |
| 3 | Draft | Cancelled | دارنده اختیار لغو ثبت | CancelCaseRegistration | دلیل معتبر | خروج پیش‌نویس از گردش و حفظ سابقه | CaseRegistrationCancelled | اختیار یا دلیل غایب | AC-086 |
| 4 | Open | DestinationReview | کارگزار مجاز | ReviewCaseDestination | شاهد خطای مقصد | ارجاع به بررسی انسانی و حفظ مالکیت و سوابق | CaseDestinationDisputed | تلاش برای تغییر Tenant یا انتقال مستقیم | AC-086، AC-087 |
| 5 | DestinationReview | Open | کارگزار مجاز | ReviewCaseDestination | تصمیم مستند معتبر بر درستی مقصد یا امکان ادامه طبق گردش | ثبت نتیجه بررسی و رفع اختلاف | CaseDestinationReviewed | اختلاف تعیین‌تکلیف‌نشده یا اختیار ناکافی | AC-086 |
| 6 | DestinationReview | Cancelled | کارگزار مجاز | CancelCaseRegistration | مقصد اشتباه، دلیل و تعیین تکلیف شواهد و آثار پرونده طبق BR-065 و BR-079 | حفظ اصل و امکان ثبت مستقل مجاز در مقصد صحیح | CaseRegistrationCancelled | تعهد یا مغایرت باز و تلاش برای تغییر مستقیم مالکیت | AC-086، AC-087 |
| 7 | Open | Cancelled | کارگزار مجاز | CancelCaseRegistration | دلیل معتبر لغو ثبت و تعیین تکلیف آثار طبق BR-065 و BR-079 | خروج ثبت از صف و حفظ سابقه و روابط معتبر | CaseRegistrationCancelled | دلیل یا شواهد غایب و تعهد باز | AC-086 |
| 8 | Open | Duplicate | کارگزار مجاز | ResolveDuplicateCase | تشخیص اولیه و پرونده اصلی همان Tenant، تعیین تکلیف تعارض سابقه | حفظ تاریخچه و ارتباط با پرونده اصلی و خروج از صف فعال | DuplicateCaseResolved | Tenant متفاوت، تعارض ارزیابی یا پرداخت حل‌نشده | AC-006، AC-077 |
| 9 | Duplicate | Open | کارگزار مجاز | CorrectDuplicateDecision | بازبینی مستند اثر تصمیم و سابقه | اصلاح رابطه و بازگرداندن به گردش مجاز؛ سوابق حفظ می‌شوند | DuplicateDecisionCorrected | بازگشت خودکار آثار یا تعارض حل‌نشده | AC-077 |
| 10 | Open | Closed | کارگزار مجاز | CloseCase | همه شروط BR-065 و ADR-063 و ADR-067، دلیل و شواهد، احراز تازه | خاتمه دستی و ثبت وضعیت قبل و بعد | CaseClosed | مدرک ضروری، اعتراض معتبر باز یا در حال بررسی، ارزیابی یا درخواست حل‌نشده، مانده یا مغایرت باز | AC-015، AC-016، AC-063، AC-066 |
| 11 | Closed | Open | کارگزار مجاز | ReopenCase | دلیل و احراز تازه | حفظ سوابق خاتمه، درخواست نهایی و پرداخت؛ عمل بعد مستقل | CaseReopened | اختیار لغوشده، دلیل غایب، بازگشایی دوم بدون تغییر معتبر | AC-016، AC-064، AC-066 |
| 12 | Open | Open | مسئول مجاز همان داده | CorrectCaseRegistration | اعتبارسنجی دوباره داده الزامی و حفظ مالکیت | ثبت ارزش قبلی و جدید و مرجع | CaseRegistrationCorrected | داده نامعتبر یا تغییر مستقیم Tenant | AC-086 |

## تحویل بیمه‌گر

تحویل بعد از ثبت نهایی و در چرخه مستقل است. رد، توقف رابطه یا وضعیت تحویل، Tenant مالک را عوض نمی‌کند. پس از موفقیت، اصلاح با نقش مجاز کارگزاری و دید بیمه‌گر تا ارجاع محدود به رسید و وضعیت است.

```mermaid
stateDiagram-v2
    state "در انتظار تحویل" as Pending
    state "تحویل موفق" as Delivered
    state "رد تحویل" as Rejected
    state "بررسی تحویل متوقف یا ردشده" as Review
    state "تعیین تکلیف تحویل" as Resolved
    [*] --> Pending: 1
    Pending --> Delivered: 2
    Pending --> Rejected: 3
    Pending --> Review: 4
    Rejected --> Review: 5
    Review --> Resolved: 6
```

| ردیف | مبدأ | مقصد | بازیگر | اختیار لازم | پیش‌شرط | اثر | رخداد ممیزی | شرط شکست | معیار پذیرش |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | [*] | Pending | Backend پس از ثبت مجاز بیمه‌گر | RegisterInsurerCase | پرونده نهایی، رابطه معتبر و مقصد صحیح در ثبت | ایجاد رسید و صف تحویل؛ اصلاح اولیه فقط برای ثبت‌کننده مجاز تا تحویل | InsurerHandoffPending | ثبت نهایی ناموفق یا رابطه نامعتبر | AC-030، AC-087 |
| 2 | Pending | Delivered | مسئول مجاز کارگزاری مقصد | AcceptInsurerHandoff | تحویل جاری و مقصد معتبر و اختیار منبع | ثبت تحویل؛ پایان اصلاح اولیه بیمه‌گر | InsurerHandoffDelivered | اختیار یا رابطه لازم غایب | AC-030، AC-087 |
| 3 | Pending | Rejected | مسئول مجاز کارگزاری مقصد | RejectInsurerHandoff | اختیار و دلیل رد | ثبت رد و سابقه؛ مالکیت برقرار | InsurerHandoffRejected | دلیل غایب یا کارگزاری نامرتبط | AC-087 |
| 4 | Pending | Review | مسئول مجاز کارگزاری مقصد | ReviewInsurerHandoff | قطع رابطه یا تعلیق یا گزارش مقصد اشتباه | ارجاع به تعیین تکلیف انسانی و توقف کار تازه وابسته | InsurerHandoffHeld | ادامه با رابطه یا اختیار نامعتبر | AC-076، AC-087 |
| 5 | Rejected | Review | مسئول مجاز کارگزاری مقصد | ReviewInsurerHandoff | رد مستند یا اختلاف مقصد | رسیدگی به دلیل رد و حفظ ثبت و سابقه | InsurerHandoffReviewStarted | حذف یا انتقال اصل | AC-087 |
| 6 | Review | Resolved | مسئول مجاز کارگزاری مقصد | ResolveInsurerHandoff | تصمیم مستند روی ثبت موجود یا ثبت مستقل طبق گردش کار و تفویض جاری | رابطه با ثبت اولیه و دلیل تصمیم حفظ می‌شود | InsurerHandoffResolved | قاعده استثنا یا اختیار معتبر در دسترس نیست | AC-076، AC-087 |

## ارزیابی

نوبت با عرضه و تخصیص مستقل مرتبط است. Approved، Terminated و Cancelled نوبت‌های پایان‌یافته‌اند. PendingAssignment، Offered، Assigned، InProgress، AwaitingDocuments، ReportSubmitted، UnderBrokerReview، CorrectionRequired و Recalled فعال‌اند و شمارشان برای هر پرونده حداکثر یک است.

```mermaid
stateDiagram-v2
    state "منتظر تعیین ارزیاب" as PendingAssignment
    state "عرضه‌شده" as Offered
    state "تخصیص‌یافته" as Assigned
    state "در ارزیابی" as InProgress
    state "منتظر مدرک" as AwaitingDocuments
    state "گزارش ارسال‌شده" as ReportSubmitted
    state "در بررسی کارگزار" as UnderBrokerReview
    state "نیازمند اصلاح" as CorrectionRequired
    state "تخصیص پس‌گرفته" as Recalled
    state "تأیید" as Approved
    state "خاتمه مستدل" as Terminated
    state "لغوشده" as Cancelled
    [*] --> PendingAssignment: 1
    PendingAssignment --> Offered: 2
    Recalled --> Offered: 3
    Offered --> PendingAssignment: 4
    Offered --> Assigned: 5
    PendingAssignment --> Assigned: 6
    Assigned --> InProgress: 7
    InProgress --> AwaitingDocuments: 8
    AwaitingDocuments --> InProgress: 9
    InProgress --> InProgress: 10
    CorrectionRequired --> CorrectionRequired: 11
    InProgress --> ReportSubmitted: 12
    CorrectionRequired --> ReportSubmitted: 13
    ReportSubmitted --> UnderBrokerReview: 14
    UnderBrokerReview --> CorrectionRequired: 15
    UnderBrokerReview --> Approved: 16
    Assigned --> Recalled: 17
    InProgress --> Recalled: 18
    AwaitingDocuments --> Recalled: 19
    CorrectionRequired --> Recalled: 20
    PendingAssignment --> Cancelled: 21
    PendingAssignment --> Terminated: 22
    Offered --> Cancelled: 23
    Offered --> Terminated: 24
    Assigned --> Cancelled: 25
    Assigned --> Terminated: 26
    InProgress --> Cancelled: 27
    InProgress --> Terminated: 28
    AwaitingDocuments --> Cancelled: 29
    AwaitingDocuments --> Terminated: 30
    ReportSubmitted --> Cancelled: 31
    ReportSubmitted --> Terminated: 32
    UnderBrokerReview --> Cancelled: 33
    UnderBrokerReview --> Terminated: 34
    CorrectionRequired --> Cancelled: 35
    CorrectionRequired --> Terminated: 36
    Recalled --> Cancelled: 37
    Recalled --> Terminated: 38
```

| ردیف | مبدأ | مقصد | بازیگر | اختیار لازم | پیش‌شرط | اثر | رخداد ممیزی | شرط شکست | معیار پذیرش |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | [*] | PendingAssignment | اپراتور در اولیه، کارگزار در مجدد | MarkAssessmentReady یا CreateReassessment | کفایت اولیه یا دلیل، دامنه و پیوند معتبر نوبت مجدد؛ بدون نوبت فعال | ساخت نوبت مستقل | AssessmentRoundCreated | نوبت فعال دوم یا شرط کفایت یا دلیل غایب | AC-005، AC-055، AC-079 |
| 2 | PendingAssignment | Offered | Backend پس از اقدام مجاز | MarkAssessmentReady یا ManageAssessmentOffer | ارزیاب واجد شرایط و فقدان عرضۀ یا تخصیص فعال | ایجاد عرضۀ جدید با نمای حداقلی و مهلت معتبر | AssessmentOfferOpened | در نبود ارزیاب، وضعیت جاری و رسیدگی کارگزار حفظ می‌شود | AC-008، AC-049 |
| 3 | Recalled | Offered | Backend پس از اقدام مجاز | MarkAssessmentReady یا ManageAssessmentOffer | ارزیاب واجد شرایط و فقدان عرضۀ یا تخصیص فعال | ایجاد عرضۀ جدید با نمای حداقلی و مهلت معتبر | AssessmentOfferOpened | در نبود ارزیاب، وضعیت جاری و رسیدگی کارگزار حفظ می‌شود | AC-008، AC-049 |
| 4 | Offered | PendingAssignment | Backend یا کارگزار | سیاست مهلت یا ManageAssessmentOffer | انقضا یا لغو مجاز بدون پذیرش قطعی | پایان عرضه و امکان عرضه تازه | AssessmentOfferExpired یا AssessmentOfferCancelled | عرضه‌ای که پذیرش معتبر آن قبلاً ثبت شده است | AC-049، AC-050 |
| 5 | Offered | Assigned | ارزیاب پذیرنده | AcceptAssessmentOffer | صلاحیت جاری و مهلت معتبر و نبود تعارض | پایان عرضه و تخصیص واحد به‌صورت اتمیک؛ تکرار برنده همان نتیجه | AssessmentOfferAccepted | انقضا، لغو یا پذیرنده رقیب متأخر | AC-009، AC-050 |
| 6 | PendingAssignment | Assigned | کارگزار | AssignReassessment | نوبت مجدد بدون عرضه یا تخصیص جاری، ارزیاب واجد شرایط دیگر | ایجاد تخصیص همان نوبت | AssessmentAssignmentStarted | عرضه یا تخصیص جاری یا ارزیاب فاقد صلاحیت | AC-055 |
| 7 | Assigned | InProgress | ارزیاب | StartAssessment | تخصیص معتبر | شروع رسیدگی | AssessmentStarted | اختیار پایان‌یافته | AC-011 |
| 8 | InProgress | AwaitingDocuments | ارزیاب | RecordAssessmentDocumentWait | نیاز مستند و تخصیص جاری | انتظار و در صورت اختیار مستقل، درخواست مدرک | AssessmentDocumentWaitRecorded | قلم، مخاطب یا تخصیص نامعتبر | AC-004، AC-052 |
| 9 | AwaitingDocuments | InProgress | ارزیاب | ResumeAssessment | تخصیص و تصمیم انسانی مجاز درباره کفایت | ادامه رسیدگی با چرخه مستقل مدارک | AssessmentResumed | ادامه بدون کفایت یا اختیار | AC-052 |
| 10 | InProgress | InProgress | ارزیاب | EditAssessmentReport یا RequestAssessmentDocuments | تخصیص جاری و اختیار قلم یا پیش‌نویس | ثبت پیش‌نویس یا درخواست مستقل، با منشأ | AssessmentReportDraftUpdated یا DocumentRequestCreated | نسخه یا اختیار قلم نامعتبر | AC-004، AC-051 |
| 11 | CorrectionRequired | CorrectionRequired | کارگزار و ارزیاب مجاز در اقدام مستقل | AuthorizeReportCorrection یا EditAssessmentReport | اعطا با دلیل، ارزیاب واجد شرایط و نسخه مشخص؛ ویرایش فقط طبق اختیار جاری | ثبت اختیار کنترل‌شده یا پیش‌نویس نسخه تازه | ReportCorrectionAuthorized یا AssessmentReportDraftUpdated | ارزیاب فاقد صلاحیت، تخصیص فعال دیگر یا نسخه قبلی غیرقابل تغییر | AC-052، AC-053، AC-085 |
| 12 | InProgress | ReportSubmitted | ارزیاب | SubmitAssessmentReport | نسخه معتبر و اختیار جاری، نسخه تازه در اصلاح | تثبیت نسخه و پایان تخصیص | AssessmentReportSubmitted | لغو، خاتمه یا پس‌گیری مقدم و گزارش ناقص | AC-011، AC-051، AC-053، AC-085 |
| 13 | CorrectionRequired | ReportSubmitted | ارزیاب | SubmitAssessmentReport | نسخه معتبر و اختیار جاری، نسخه تازه در اصلاح | تثبیت نسخه و پایان تخصیص | AssessmentReportSubmitted | لغو، خاتمه یا پس‌گیری مقدم و گزارش ناقص | AC-011، AC-051، AC-053، AC-085 |
| 14 | ReportSubmitted | UnderBrokerReview | کارگزار | ReviewAssessmentReport | نسخه ارسالی مشخص | ثبت آغاز بررسی نسخه | AssessmentReportReviewStarted | نسخه نامعتبر | AC-052 |
| 15 | UnderBrokerReview | CorrectionRequired | کارگزار | RequestReportCorrection | دلیل و نسخه مشخص | حفظ نسخه؛ اصلاح با اختیار کنترل‌شده | AssessmentReportReturnedForCorrection | فاقد دلیل یا نسخه قطعی | AC-052، AC-053 |
| 16 | UnderBrokerReview | Approved | کارگزار | ApproveAssessmentReport | تأیید انسانی برای نسخه مشخص | ثبت همان تأیید، چرخه‌های دیگر مستقل | AssessmentReportApproved | نسخه یا گذار نامعتبر | AC-019، AC-053، AC-054 |
| 17 | Assigned | Recalled | کارگزار | RecallAssessmentAssignment | تخصیص جاری و دلیل | قطع اختیار تخصیص و حفظ نسخه و شواهد | AssessmentAssignmentRecalled | ارسال موفق مقدم یا تخصیص پایان‌یافته | AC-010، AC-051، AC-085 |
| 18 | InProgress | Recalled | کارگزار | RecallAssessmentAssignment | تخصیص جاری و دلیل | قطع اختیار تخصیص و حفظ نسخه و شواهد | AssessmentAssignmentRecalled | ارسال موفق مقدم یا تخصیص پایان‌یافته | AC-010، AC-051، AC-085 |
| 19 | AwaitingDocuments | Recalled | کارگزار | RecallAssessmentAssignment | تخصیص جاری و دلیل | قطع اختیار تخصیص و حفظ نسخه و شواهد | AssessmentAssignmentRecalled | ارسال موفق مقدم یا تخصیص پایان‌یافته | AC-010، AC-051، AC-085 |
| 20 | CorrectionRequired | Recalled | کارگزار | RecallAssessmentAssignment | تخصیص جاری و دلیل | قطع اختیار تخصیص و حفظ نسخه و شواهد | AssessmentAssignmentRecalled | ارسال موفق مقدم یا تخصیص پایان‌یافته | AC-010، AC-051، AC-085 |
| 21 | PendingAssignment | Cancelled | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundCancelled | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 22 | PendingAssignment | Terminated | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundTerminated | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 23 | Offered | Cancelled | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundCancelled | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 24 | Offered | Terminated | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundTerminated | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 25 | Assigned | Cancelled | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundCancelled | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 26 | Assigned | Terminated | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundTerminated | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 27 | InProgress | Cancelled | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundCancelled | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 28 | InProgress | Terminated | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundTerminated | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 29 | AwaitingDocuments | Cancelled | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundCancelled | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 30 | AwaitingDocuments | Terminated | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundTerminated | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 31 | ReportSubmitted | Cancelled | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundCancelled | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 32 | ReportSubmitted | Terminated | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundTerminated | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 33 | UnderBrokerReview | Cancelled | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundCancelled | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 34 | UnderBrokerReview | Terminated | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundTerminated | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 35 | CorrectionRequired | Cancelled | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundCancelled | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 36 | CorrectionRequired | Terminated | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundTerminated | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 37 | Recalled | Cancelled | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundCancelled | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |
| 38 | Recalled | Terminated | کارگزار | ResolveAssessmentRound | نوبت غیرپایانی، اختیار جاری و دلیل | پایان عرضه و اختیار تخصیص؛ حفظ گزارش و سابقه؛ کنترل جداگانه مدارک ضروری | AssessmentRoundTerminated | نوبت پایانی، علت یا اختیار نامعتبر | AC-085 |

## عرضه ارزیابی

عرضه دوباره رکورد تازه دارد. پیش‌فرض ۲۴ ساعت و مهلت جاری ثبت می‌شوند. تغییر تنظیم مهلت ثبت‌شده را بازنویسی نمی‌کند. ارزیاب قبلی در عرضه نوبت مجدد با صلاحیت جاری و بدون منع مستدل همان نوبت مجاز است.

```mermaid
stateDiagram-v2
    state "فعال" as Active
    state "پذیرفته" as Accepted
    state "منقضی" as Expired
    state "لغوشده" as Cancelled
    [*] --> Active: 1
    Active --> Accepted: 2
    Active --> Expired: 3
    Active --> Cancelled: 4
```

| ردیف | مبدأ | مقصد | بازیگر | اختیار لازم | پیش‌شرط | اثر | رخداد ممیزی | شرط شکست | معیار پذیرش |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | [*] | Active | Backend پس از اقدام مجاز | MarkAssessmentReady یا ManageAssessmentOffer | نوبت معتبر بدون عرضۀ و تخصیص فعال و دست‌کم یک ارزیاب واجد شرایط | نمای حداقلی BR-051 و مهلت ثبت‌شده | AssessmentOfferOpened | نبود ارزیاب یا نوبت معتبر | AC-008، AC-049 |
| 2 | Active | Accepted | ارزیاب | AcceptAssessmentOffer | صلاحیت و اختیار جاری، داخل مهلت | پایان اتمیک عرضه و ساخت تخصیص واحد | AssessmentOfferAccepted | لغو، انقضا یا پذیرش مقدم | AC-009، AC-050 |
| 3 | Active | Expired | Backend | اجرای سیاست مهلت | مهلت رسیده و پذیرش موفق غایب | پایان مهلت مستقل از اعلان | AssessmentOfferExpired | پذیرش معتبر قبلی | AC-049، AC-050 |
| 4 | Active | Cancelled | کارگزار | ManageAssessmentOffer یا ResolveAssessmentRound | عرضه جاری و شرایط لغو یا تعیین تکلیف نوبت | قطع امکان پذیرش و حفظ سابقه | AssessmentOfferCancelled | عرضه پایان‌یافته | AC-049، AC-085 |

## تخصیص ارزیابی

هر تخصیص پایان‌یافته سابقه مستقل دارد. تکرار یک اقدام، اختیار تخصیص قدیمی را احیا نمی‌کند. خروج یا تعلیق ارزیاب، صلاحیت اقدام بعدی را دوباره تحت کنترل قرار می‌دهد.

```mermaid
stateDiagram-v2
    state "تخصیص فعال" as Active
    state "پایان با ارسال گزارش" as Completed
    state "پس‌گرفته یا پایان با تعیین تکلیف نوبت" as Recalled
    [*] --> Active: 1
    Active --> Completed: 2
    Active --> Recalled: 3
```

| ردیف | مبدأ | مقصد | بازیگر | اختیار لازم | پیش‌شرط | اثر | رخداد ممیزی | شرط شکست | معیار پذیرش |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | [*] | Active | ارزیاب یا کارگزار حسب مسیر | AcceptAssessmentOffer، AssignReassessment یا AuthorizeReportCorrection | پذیرش معتبر، انتخاب مستقیم مجدد یا اختیار اصلاح معتبر، بدون تخصیص فعال دیگر | ثبت مسئول و منبع اختیار | AssessmentAssignmentStarted یا ReportCorrectionAuthorized | اختیار یا صلاحیت نامعتبر | AC-050، AC-052، AC-055، AC-085 |
| 2 | Active | Completed | ارزیاب | SubmitAssessmentReport | ارسال مجاز نسخه معتبر | پایان اختیار ناشی از تخصیص و حفظ نسخه | AssessmentAssignmentCompleted | پس‌گیری، لغو یا خاتمه مقدم | AC-051، AC-053، AC-085 |
| 3 | Active | Recalled | کارگزار | RecallAssessmentAssignment یا ResolveAssessmentRound | دلیل و اختیار جاری | قطع اختیار و حفظ پیش‌نویس و مدارک | AssessmentAssignmentRecalled یا AssessmentRoundTerminated | ارسال موفق مقدم یا تخصیص پایان‌یافته | AC-010، AC-051، AC-085 |

## درخواست تکمیل مدارک

این جدول در سطح جفت قلم و مخاطب است. درخواست تجمیعی در نمودار بعدی پیگیری می‌شود. قبول یا لغو معتبر یک قلم فقط همان جفت را تعیین تکلیف می‌کند.

```mermaid
stateDiagram-v2
    state "درخواست‌شده" as Requested
    state "پاسخ رسیده" as Submitted
    state "در بررسی" as UnderReview
    state "اختلاف در بررسی" as Disputed
    state "نیازمند اصلاح" as RequiresCorrection
    state "پذیرفته" as Accepted
    state "لغوشده" as Cancelled
    [*] --> Requested: 1
    Requested --> Submitted: 2
    RequiresCorrection --> Submitted: 3
    Submitted --> UnderReview: 4
    UnderReview --> Disputed: 5
    UnderReview --> Accepted: 6
    UnderReview --> RequiresCorrection: 7
    Disputed --> Accepted: 8
    Disputed --> RequiresCorrection: 9
    Requested --> Cancelled: 10
    Submitted --> Cancelled: 11
    UnderReview --> Cancelled: 12
    Disputed --> Cancelled: 13
    RequiresCorrection --> Cancelled: 14
    Accepted --> Requested: 15
    Cancelled --> Requested: 16
```

| ردیف | مبدأ | مقصد | بازیگر | اختیار لازم | پیش‌شرط | اثر | رخداد ممیزی | شرط شکست | معیار پذیرش |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | [*] | Requested | اپراتور، کارگزار یا ارزیاب مجاز | RequestDocuments | مالکیت، مرحله و مخاطب معتبر | ثبت قلم، وصف، مخاطب، ضرورت و تاریخچه | DocumentItemRequested | مخاطب یا اختیار نامعتبر | AC-004، AC-078 |
| 2 | Requested | Submitted | مخاطب مجاز | RespondToDocumentItem | رابطه جاری و پاسخ همان قلم | ثبت فایل یا اطلاعات و نسخه همان پاسخ | DocumentResponseSubmitted | اختیار لغوشده یا قلم نامرتبط | AC-004، AC-046، AC-090 |
| 3 | RequiresCorrection | Submitted | مخاطب مجاز | RespondToDocumentItem | رابطه جاری و پاسخ همان قلم | ثبت فایل یا اطلاعات و نسخه همان پاسخ | DocumentResponseSubmitted | اختیار لغوشده یا قلم نامرتبط | AC-004، AC-046، AC-090 |
| 4 | Submitted | UnderReview | بررسی‌کننده مجاز | ReviewDocumentItem | نسخه مشخص و قلم مجاز | ثبت بررسی همان نسخه | DocumentReviewStarted | نسخه یا قلم نامعتبر | AC-004، AC-046 |
| 5 | UnderReview | Disputed | بررسی‌کننده مجاز | EscalateDocumentDispute | تعارض مستند | حفظ نظرها و ارجاع انسانی | DocumentReviewDisputed | نظر نامستند یا اختیار ناکافی | AC-078 |
| 6 | UnderReview | Accepted | مسئول مجاز بررسی یا حل اختلاف | ResolveDocumentReview | نسخه و نتیجه معتبر؛ دلیل در اصلاح؛ تصمیم انسانی در تعارض | ثبت نتیجه روی همان نسخه و مخاطب | DocumentResponseAccepted | تعارض باز یا دلیل لازم غایب | AC-004، AC-046، AC-078 |
| 7 | UnderReview | RequiresCorrection | مسئول مجاز بررسی یا حل اختلاف | ResolveDocumentReview | نسخه و نتیجه معتبر؛ دلیل در اصلاح؛ تصمیم انسانی در تعارض | ثبت نتیجه روی همان نسخه و مخاطب | DocumentCorrectionRequested | تعارض باز یا دلیل لازم غایب | AC-004، AC-046، AC-078 |
| 8 | Disputed | Accepted | مسئول مجاز بررسی یا حل اختلاف | ResolveDocumentReview | نسخه و نتیجه معتبر؛ دلیل در اصلاح؛ تصمیم انسانی در تعارض | ثبت نتیجه روی همان نسخه و مخاطب | DocumentResponseAccepted | تعارض باز یا دلیل لازم غایب | AC-004، AC-046، AC-078 |
| 9 | Disputed | RequiresCorrection | مسئول مجاز بررسی یا حل اختلاف | ResolveDocumentReview | نسخه و نتیجه معتبر؛ دلیل در اصلاح؛ تصمیم انسانی در تعارض | ثبت نتیجه روی همان نسخه و مخاطب | DocumentCorrectionRequested | تعارض باز یا دلیل لازم غایب | AC-004، AC-046، AC-078 |
| 10 | Requested | Cancelled | مسئول مجاز | CancelDocumentItem | دلیل و تعیین تکلیف نیاز قلم ضروری | حفظ پاسخ و سابقه بررسی | DocumentItemCancelled | نیاز ضروری تعیین‌تکلیف‌نشده | AC-078 |
| 11 | Submitted | Cancelled | مسئول مجاز | CancelDocumentItem | دلیل و تعیین تکلیف نیاز قلم ضروری | حفظ پاسخ و سابقه بررسی | DocumentItemCancelled | نیاز ضروری تعیین‌تکلیف‌نشده | AC-078 |
| 12 | UnderReview | Cancelled | مسئول مجاز | CancelDocumentItem | دلیل و تعیین تکلیف نیاز قلم ضروری | حفظ پاسخ و سابقه بررسی | DocumentItemCancelled | نیاز ضروری تعیین‌تکلیف‌نشده | AC-078 |
| 13 | Disputed | Cancelled | مسئول مجاز | CancelDocumentItem | دلیل و تعیین تکلیف نیاز قلم ضروری | حفظ پاسخ و سابقه بررسی | DocumentItemCancelled | نیاز ضروری تعیین‌تکلیف‌نشده | AC-078 |
| 14 | RequiresCorrection | Cancelled | مسئول مجاز | CancelDocumentItem | دلیل و تعیین تکلیف نیاز قلم ضروری | حفظ پاسخ و سابقه بررسی | DocumentItemCancelled | نیاز ضروری تعیین‌تکلیف‌نشده | AC-078 |
| 15 | Accepted | Requested | مسئول مجاز | ReopenDocumentItem | بازگشایی با دلیل، قلم و اختیار مشروع | باز شدن قلم مشخص با حفظ نتیجه قبلی | DocumentItemReopened | دامنه یا دلیل نامعتبر | AC-078 |
| 16 | Cancelled | Requested | مسئول مجاز | ReopenDocumentItem | بازگشایی با دلیل، قلم و اختیار مشروع | باز شدن قلم مشخص با حفظ نتیجه قبلی | DocumentItemReopened | دامنه یا دلیل نامعتبر | AC-078 |

## وضعیت کلی درخواست مدرک

بازگشایی دامنه مشخص دارد. تأیید کفایت پرونده با اپراتور است. پایان تخصیص ارزیاب، درخواست‌های باز را خودکار تکمیل یا لغو نمی‌کند.

```mermaid
stateDiagram-v2
    state "باز" as Open
    state "تکمیل" as Completed
    state "لغوشده" as Cancelled
    [*] --> Open: 1
    Open --> Completed: 2
    Open --> Cancelled: 3
    Completed --> Open: 4
    Cancelled --> Open: 5
```

| ردیف | مبدأ | مقصد | بازیگر | اختیار لازم | پیش‌شرط | اثر | رخداد ممیزی | شرط شکست | معیار پذیرش |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | [*] | Open | نقش مجاز | RequestDocuments | حداقل یک قلم و مخاطب معتبر | شروع پیگیری مستقل اقلام | DocumentRequestCreated | مرحله یا مخاطب نامعتبر | AC-004 |
| 2 | Open | Completed | Backend براساس تصمیم معتبر | نحوه تجمیع BR-074 | تمام اقلام ضروری هر مخاطب پذیرفته یا معتبر لغو شده‌اند | بازتاب تجمیع بدون گذار خودکار پرونده | DocumentRequestCompleted | قلم ضروری باز | AC-005، AC-078 |
| 3 | Open | Cancelled | مسئول مجاز | CancelDocumentRequest | دلیل و تعیین تکلیف اقلام و اثر بر ارزیابی | حفظ تاریخچه و نیازهای تعیین‌تکلیف‌شده | DocumentRequestCancelled | قلم ضروری فاقد تعیین تکلیف | AC-078 |
| 4 | Completed | Open | مسئول مجاز | ReopenDocumentRequest | دلیل، اختیار و اقلام مشخص | بازکردن اقلام مجاز و حفظ تاریخچه | DocumentRequestReopened | دامنه یا منبع نامعتبر | AC-078 |
| 5 | Cancelled | Open | مسئول مجاز | ReopenDocumentRequest | دلیل، اختیار و اقلام مشخص | بازکردن اقلام مجاز و حفظ تاریخچه | DocumentRequestReopened | دامنه یا منبع نامعتبر | AC-078 |

## درخواست خسارت

Draft، Submitted و UnderReview به‌ترتیب متناظر Preparing، Sent و Reviewing در طرح پیشین‌اند. Accepted، FinalRejection و سایر نتیجه‌ها وضعیت بررسی‌اند. ApprovedAmount و وضعیت مالی جدا هستند. Settled، NoPaymentDue، RejectedResolved، Cancelled و Superseded نتایج تعیین تکلیف نهایی‌اند. در نمودار، این نتیجه‌ها کنار بررسی آمده‌اند تا قید پیوندشان روشن باشد. نسخه پاسخ و مبلغ پیشین حفظ می‌شوند.

```mermaid
stateDiagram-v2
    state "پیش‌نویس" as Draft
    state "ارسال‌شده" as Submitted
    state "در بررسی" as UnderReview
    state "پذیرفته‌شده" as Accepted
    state "نیازمند اصلاح" as RequiresCorrection
    state "منتظر ارزیابی مجدد" as AwaitingReassessment
    state "رد قابل اصلاح" as CorrectableRejection
    state "رد نهایی" as FinalRejection
    state "در اصلاح نسخه" as Revising
    state "در تعیین تکلیف اصل" as ReplacementReview
    state "پذیرفته و تسویه‌شده" as Settled
    state "پذیرفته بدون مبلغ لازم" as NoPaymentDue
    state "رد نهایی تعیین‌تکلیف‌شده" as RejectedResolved
    state "لغو معتبر" as Cancelled
    state "جایگزینی تعیین‌تکلیف‌شده" as Superseded
    [*] --> Draft: 1
    Draft --> Submitted: 2
    Revising --> Submitted: 3
    Submitted --> UnderReview: 4
    UnderReview --> Accepted: 5
    UnderReview --> RequiresCorrection: 6
    UnderReview --> AwaitingReassessment: 7
    UnderReview --> CorrectableRejection: 8
    UnderReview --> FinalRejection: 9
    RequiresCorrection --> Revising: 10
    CorrectableRejection --> Revising: 11
    AwaitingReassessment --> Revising: 12
    Accepted --> Accepted: 13
    Accepted --> Settled: 14
    Accepted --> NoPaymentDue: 15
    FinalRejection --> RejectedResolved: 16
    Draft --> Cancelled: 17
    Submitted --> Cancelled: 18
    UnderReview --> Cancelled: 19
    RequiresCorrection --> Cancelled: 20
    AwaitingReassessment --> Cancelled: 21
    CorrectableRejection --> Cancelled: 22
    Revising --> Cancelled: 23
    FinalRejection --> Cancelled: 24
    Accepted --> Cancelled: 25
    Submitted --> ReplacementReview: 26
    UnderReview --> ReplacementReview: 27
    Accepted --> ReplacementReview: 28
    RequiresCorrection --> ReplacementReview: 29
    AwaitingReassessment --> ReplacementReview: 30
    CorrectableRejection --> ReplacementReview: 31
    FinalRejection --> ReplacementReview: 32
    Revising --> ReplacementReview: 33
    ReplacementReview --> Superseded: 34
```

| ردیف | مبدأ | مقصد | بازیگر | اختیار لازم | پیش‌شرط | اثر | رخداد ممیزی | شرط شکست | معیار پذیرش |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | [*] | Draft | کارگزار | CreateClaimRequest | پرونده و اختیار جاری | مرجع مستقل، پیش‌نویس ناقص مجاز | ClaimDraftCreated | منبع یا وضعیت پرونده نامعتبر | AC-012، AC-056 |
| 2 | Draft | Submitted | کارگزار | SubmitClaimRequest | شروط BR-057 و نسخه معتبر؛ در ارسال مجدد مقصد ثابت | تثبیت نسخه، مرجع گزارش و اقلام ارجاعی | ClaimVersionSubmitted | بیمه‌نامه، پوشش، مدرک الزامی یا رابطه نامعتبر | AC-013، AC-056، AC-067 |
| 3 | Revising | Submitted | کارگزار | SubmitClaimRequest | شروط BR-057 و نسخه معتبر؛ در ارسال مجدد مقصد ثابت | تثبیت نسخه، مرجع گزارش و اقلام ارجاعی | ClaimVersionSubmitted | بیمه‌نامه، پوشش، مدرک الزامی یا رابطه نامعتبر | AC-013، AC-056، AC-067 |
| 4 | Submitted | UnderReview | بیمه‌گر مقصد | ReviewClaimRequest | نسخه ارجاعی معتبر و اختیار همان مقصد | آغاز بررسی همان نسخه | ClaimReviewStarted | مقصد دیگر یا اختیار لغوشده | AC-013، AC-018 |
| 5 | UnderReview | Accepted | بیمه‌گر مقصد | AcceptClaimRequest | اختیار نتیجه، نسخه معتبر و دلیل برای همه نتیجه‌ها جز پذیرش | ثبت پاسخ وابسته به نسخه با زمان و هویت | ClaimResponseRecorded | نسخه قدیمی یا فقدان دلیل لازم | AC-013، AC-058، AC-067 |
| 6 | UnderReview | RequiresCorrection | بیمه‌گر مقصد | RequireClaimCorrection | اختیار نتیجه، نسخه معتبر و دلیل برای همه نتیجه‌ها جز پذیرش | ثبت پاسخ وابسته به نسخه با زمان و هویت | ClaimResponseRecorded | نسخه قدیمی یا فقدان دلیل لازم | AC-013، AC-058، AC-067 |
| 7 | UnderReview | AwaitingReassessment | بیمه‌گر مقصد | RequireReassessment | اختیار نتیجه، نسخه معتبر و دلیل برای همه نتیجه‌ها جز پذیرش | ثبت پاسخ وابسته به نسخه با زمان و هویت | ClaimResponseRecorded | نسخه قدیمی یا فقدان دلیل لازم | AC-013، AC-058، AC-067 |
| 8 | UnderReview | CorrectableRejection | بیمه‌گر مقصد | RejectClaimRequest | اختیار نتیجه، نسخه معتبر و دلیل برای همه نتیجه‌ها جز پذیرش | ثبت پاسخ وابسته به نسخه با زمان و هویت | ClaimResponseRecorded | نسخه قدیمی یا فقدان دلیل لازم | AC-013، AC-058، AC-067 |
| 9 | UnderReview | FinalRejection | بیمه‌گر مقصد | RejectClaimRequest | اختیار نتیجه، نسخه معتبر و دلیل برای همه نتیجه‌ها جز پذیرش | ثبت پاسخ وابسته به نسخه با زمان و هویت | ClaimResponseRecorded | نسخه قدیمی یا فقدان دلیل لازم | AC-013، AC-058، AC-067 |
| 10 | RequiresCorrection | Revising | کارگزار | ReviseClaimRequest | رفع موضوع نسخه و گزارش یا اقلام معتبر در صورت نیاز | نسخه تازه با همان مرجع و بدون تعمیم خودکار پاسخ قدیم | ClaimRevisionCreated | تغییر مقصد یا مدرک و گزارش بی‌اعتبار | AC-013، AC-067 |
| 11 | CorrectableRejection | Revising | کارگزار | ReviseClaimRequest | رفع موضوع نسخه و گزارش یا اقلام معتبر در صورت نیاز | نسخه تازه با همان مرجع و بدون تعمیم خودکار پاسخ قدیم | ClaimRevisionCreated | تغییر مقصد یا مدرک و گزارش بی‌اعتبار | AC-013، AC-067 |
| 12 | AwaitingReassessment | Revising | کارگزار | ReviseClaimRequest | رفع موضوع نسخه و گزارش یا اقلام معتبر در صورت نیاز | نسخه تازه با همان مرجع و بدون تعمیم خودکار پاسخ قدیم | ClaimRevisionCreated | تغییر مقصد یا مدرک و گزارش بی‌اعتبار | AC-013، AC-067 |
| 13 | Accepted | Accepted | بیمه‌گر مجاز یا مسیر پلتفرم | SetApprovedAmount | نتیجه پذیرش معتبر، دلیل تغییر و احراز تازه | ثبت تصمیم مبلغ جاری و حفظ نسخه پیشین و پرداخت‌ها | ApprovedAmountRecorded | ابهام پذیرش، تخصیص تأییدنشده یا اختیار ناکافی | AC-058، AC-065 |
| 14 | Accepted | Settled | کارگزار مجاز کارگزاری مالک یا Platform Super Admin | ResolveClaimRequest | تسویه معتبر، تخصیص گیرندگان معلوم و نبود مانده، مغایرت و اعتراض معتبر باز | ثبت تعیین تکلیف با دلیل و شاهد؛ پرونده مستقل است | ClaimResolved | مانده گیرنده، منشأ یا مغایرت حل‌نشده | AC-061، AC-063، AC-088 |
| 15 | Accepted | NoPaymentDue | کارگزار مجاز کارگزاری مالک یا Platform Super Admin | ResolveClaimRequest | تصمیم معتبر بدون مبلغ قابل پرداخت و بدون تعهد یا اعتراض یا مغایرت باز | ثبت دلیل، شاهد و وضعیت مالی مستقل | ClaimResolved | مبلغ نامعلوم یا تعهد باز | AC-063، AC-088 |
| 16 | FinalRejection | RejectedResolved | کارگزار مجاز کارگزاری مالک یا Platform Super Admin | ResolveClaimRequest | رد نهایی مستند و اعتراض یا تعهد یا مغایرت باز غایب | ثبت تعیین تکلیف و حفظ پاسخ | ClaimResolved | مسیر اعتراض باز یا فاقد مبنای تخصصی Q-018 | AC-063، AC-088 |
| 17 | Draft | Cancelled | کارگزار مجاز کارگزاری مالک یا Platform Super Admin | CancelClaimRequest | لغو معتبر طبق گردش، دلیل، شاهد و نبود اعتراض، مغایرت و تعهد حل‌نشده | حفظ درخواست و آثار سابق | ClaimCancelled | لغو برای دور زدن تعهد یا اعتراض، یا اختیار نامعتبر | AC-057، AC-063، AC-088 |
| 18 | Submitted | Cancelled | کارگزار مجاز کارگزاری مالک یا Platform Super Admin | CancelClaimRequest | لغو معتبر طبق گردش، دلیل، شاهد و نبود اعتراض، مغایرت و تعهد حل‌نشده | حفظ درخواست و آثار سابق | ClaimCancelled | لغو برای دور زدن تعهد یا اعتراض، یا اختیار نامعتبر | AC-057، AC-063، AC-088 |
| 19 | UnderReview | Cancelled | کارگزار مجاز کارگزاری مالک یا Platform Super Admin | CancelClaimRequest | لغو معتبر طبق گردش، دلیل، شاهد و نبود اعتراض، مغایرت و تعهد حل‌نشده | حفظ درخواست و آثار سابق | ClaimCancelled | لغو برای دور زدن تعهد یا اعتراض، یا اختیار نامعتبر | AC-057، AC-063، AC-088 |
| 20 | RequiresCorrection | Cancelled | کارگزار مجاز کارگزاری مالک یا Platform Super Admin | CancelClaimRequest | لغو معتبر طبق گردش، دلیل، شاهد و نبود اعتراض، مغایرت و تعهد حل‌نشده | حفظ درخواست و آثار سابق | ClaimCancelled | لغو برای دور زدن تعهد یا اعتراض، یا اختیار نامعتبر | AC-057، AC-063، AC-088 |
| 21 | AwaitingReassessment | Cancelled | کارگزار مجاز کارگزاری مالک یا Platform Super Admin | CancelClaimRequest | لغو معتبر طبق گردش، دلیل، شاهد و نبود اعتراض، مغایرت و تعهد حل‌نشده | حفظ درخواست و آثار سابق | ClaimCancelled | لغو برای دور زدن تعهد یا اعتراض، یا اختیار نامعتبر | AC-057، AC-063، AC-088 |
| 22 | CorrectableRejection | Cancelled | کارگزار مجاز کارگزاری مالک یا Platform Super Admin | CancelClaimRequest | لغو معتبر طبق گردش، دلیل، شاهد و نبود اعتراض، مغایرت و تعهد حل‌نشده | حفظ درخواست و آثار سابق | ClaimCancelled | لغو برای دور زدن تعهد یا اعتراض، یا اختیار نامعتبر | AC-057، AC-063، AC-088 |
| 23 | Revising | Cancelled | کارگزار مجاز کارگزاری مالک یا Platform Super Admin | CancelClaimRequest | لغو معتبر طبق گردش، دلیل، شاهد و نبود اعتراض، مغایرت و تعهد حل‌نشده | حفظ درخواست و آثار سابق | ClaimCancelled | لغو برای دور زدن تعهد یا اعتراض، یا اختیار نامعتبر | AC-057، AC-063، AC-088 |
| 24 | FinalRejection | Cancelled | کارگزار مجاز کارگزاری مالک یا Platform Super Admin | CancelClaimRequest | لغو معتبر طبق گردش، دلیل، شاهد و نبود اعتراض، مغایرت و تعهد حل‌نشده | حفظ درخواست و آثار سابق | ClaimCancelled | لغو برای دور زدن تعهد یا اعتراض، یا اختیار نامعتبر | AC-057، AC-063، AC-088 |
| 25 | Accepted | Cancelled | کارگزار مجاز کارگزاری مالک یا Platform Super Admin | CancelClaimRequest | لغو معتبر طبق گردش، دلیل، شاهد و نبود اعتراض، مغایرت و تعهد حل‌نشده | حفظ درخواست و آثار سابق | ClaimCancelled | لغو برای دور زدن تعهد یا اعتراض، یا اختیار نامعتبر | AC-057، AC-063، AC-088 |
| 26 | Submitted | ReplacementReview | کارگزار | ReplaceClaimRequest | مقصد اشتباه، اختیار، علت و پیوند | ایجاد Draft مستقل مرتبط؛ عدم انتقال اثر پرداخت و پاسخ | ClaimReplacementLinked | تغییر مستقیم مقصد، پرداخت منتقل‌شده یا مرجع نامعتبر | AC-057، AC-067 |
| 27 | UnderReview | ReplacementReview | کارگزار | ReplaceClaimRequest | مقصد اشتباه، اختیار، علت و پیوند | ایجاد Draft مستقل مرتبط؛ عدم انتقال اثر پرداخت و پاسخ | ClaimReplacementLinked | تغییر مستقیم مقصد، پرداخت منتقل‌شده یا مرجع نامعتبر | AC-057، AC-067 |
| 28 | Accepted | ReplacementReview | کارگزار | ReplaceClaimRequest | مقصد اشتباه، اختیار، علت و پیوند | ایجاد Draft مستقل مرتبط؛ عدم انتقال اثر پرداخت و پاسخ | ClaimReplacementLinked | تغییر مستقیم مقصد، پرداخت منتقل‌شده یا مرجع نامعتبر | AC-057، AC-067 |
| 29 | RequiresCorrection | ReplacementReview | کارگزار | ReplaceClaimRequest | مقصد اشتباه، اختیار، علت و پیوند | ایجاد Draft مستقل مرتبط؛ عدم انتقال اثر پرداخت و پاسخ | ClaimReplacementLinked | تغییر مستقیم مقصد، پرداخت منتقل‌شده یا مرجع نامعتبر | AC-057، AC-067 |
| 30 | AwaitingReassessment | ReplacementReview | کارگزار | ReplaceClaimRequest | مقصد اشتباه، اختیار، علت و پیوند | ایجاد Draft مستقل مرتبط؛ عدم انتقال اثر پرداخت و پاسخ | ClaimReplacementLinked | تغییر مستقیم مقصد، پرداخت منتقل‌شده یا مرجع نامعتبر | AC-057، AC-067 |
| 31 | CorrectableRejection | ReplacementReview | کارگزار | ReplaceClaimRequest | مقصد اشتباه، اختیار، علت و پیوند | ایجاد Draft مستقل مرتبط؛ عدم انتقال اثر پرداخت و پاسخ | ClaimReplacementLinked | تغییر مستقیم مقصد، پرداخت منتقل‌شده یا مرجع نامعتبر | AC-057، AC-067 |
| 32 | FinalRejection | ReplacementReview | کارگزار | ReplaceClaimRequest | مقصد اشتباه، اختیار، علت و پیوند | ایجاد Draft مستقل مرتبط؛ عدم انتقال اثر پرداخت و پاسخ | ClaimReplacementLinked | تغییر مستقیم مقصد، پرداخت منتقل‌شده یا مرجع نامعتبر | AC-057، AC-067 |
| 33 | Revising | ReplacementReview | کارگزار | ReplaceClaimRequest | مقصد اشتباه، اختیار، علت و پیوند | ایجاد Draft مستقل مرتبط؛ عدم انتقال اثر پرداخت و پاسخ | ClaimReplacementLinked | تغییر مستقیم مقصد، پرداخت منتقل‌شده یا مرجع نامعتبر | AC-057، AC-067 |
| 34 | ReplacementReview | Superseded | کارگزار مجاز کارگزاری مالک یا Platform Super Admin | ResolveClaimReplacement | اثر مالی و عملیاتی اصل، اعتراض و مغایرت تعیین تکلیف شده‌اند | حفظ اصل و پرداخت؛ ادامه جایگزین تابع شروط ارجاع عادی | ClaimReplacementResolved | اثر مالی یا تعهد اصل نامعین | AC-057، AC-080، AC-088 |

اعتراض مرتبط با درخواست و نسخه پاسخ، طبق ADR-067، با ثبت‌کننده، زمان، دلیل و شاهد موجود برای تعیین اعتبار و نتیجه پیگیری می‌شود. این ثبت پاسخ و نسخه را حفظ می‌کند. در گذارهای تعیین تکلیف، لغو، جایگزینی و خاتمه، اعتراض معتبر باز یا در حال بررسی مانع است. مرجع و اثر تخصصی در Q-018 پیگیری می‌شوند.

## پرداخت ثبت‌شده

فقط Valid در جمع پرداخت معتبر لحاظ می‌شود. مبلغ مصوب نامعین یعنی مانده قطعی نامعین. مبلغ معلوم و مانده مثبت به انتظار پرداخت یا پرداخت جزئی می‌انجامد. تسویه یا حالت بدون پرداخت، و مازاد و مغایرت برای هر دریافت‌کننده جدا آشکارند. این نمایش‌ها فرمان خاتمه نیستند. اختلاف درباره یک پرداخت معتبر از مسیر مغایرت BR-076 با شواهد جدا پیگیری می‌شود. اثر ثبت‌شده با اصلاح یا ابطال دارای اختیار و دلیل تعیین تکلیف می‌شود.

```mermaid
stateDiagram-v2
    state "ثبت معتبر" as Valid
    state "تکرار مشکوک" as SuspectedDuplicate
    state "پرداخت بیرونی نیازمند بررسی" as Discrepancy
    state "باطل مستند" as Voided
    [*] --> Valid: 1
    [*] --> SuspectedDuplicate: 2
    [*] --> Discrepancy: 3
    SuspectedDuplicate --> Valid: 4
    Discrepancy --> Valid: 5
    Valid --> Valid: 6
    Valid --> Voided: 7
    Discrepancy --> Voided: 8
    SuspectedDuplicate --> Voided: 9
```

| ردیف | مبدأ | مقصد | بازیگر | اختیار لازم | پیش‌شرط | اثر | رخداد ممیزی | شرط شکست | معیار پذیرش |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | [*] | Valid | کارگزار یا بیمه‌گر مقصد | RecordPayment | پذیرش و مبلغ مصوب معلوم، دریافت‌کننده معتبر، مبلغ مثبت و تاریخ و منشأ و مرجع معتبر، بدون منع گردش، MFA و احراز تازه | ثبت یک اثر معتبر و بازمحاسبه | PaymentRecorded | فقدان شروط ثبت عادی یا اختیار جاری | AC-014، AC-059، AC-088 |
| 2 | [*] | SuspectedDuplicate | کارگزار یا بیمه‌گر مقصد | RecordPayment | شاهد پرداخت و مشابهت مرجع در دامنه پرداخت‌کننده، منشأ، مبلغ، تاریخ و گیرنده | ثبت شواهد و بررسی انسانی بدون افزایش تکراری جمع | PaymentDuplicateSuspected | اثر تکراری در جمع یا فقدان اختیار | AC-059، AC-080 |
| 3 | [*] | Discrepancy | کارگزار یا بیمه‌گر مقصد | RecordFinancialDiscrepancy | شاهد واقعی پرداخت بیرونی و پیش‌شرط ناقص یا مغایرت | ثبت سابقه و عدم ورود به جمع معتبر | PaymentDiscrepancyRecorded | تسویه خودکار، شواهد یا اختیار ناکافی | AC-080، AC-088 |
| 4 | SuspectedDuplicate | Valid | عامل مجاز سازمان ثبت‌کننده یا Platform Super Admin | ResolveFinancialDiscrepancy | شاهد پرداخت مستقل، تمام شروط ثبت معتبر، اختیار مستقل رفع مغایرت و احراز تازه | ثبت تعیین تکلیف و جمع دقیق | PaymentDiscrepancyResolved | کمبود شروط یا تکراری حل‌نشده | AC-059، AC-080، AC-088 |
| 5 | Discrepancy | Valid | عامل مجاز سازمان ثبت‌کننده یا Platform Super Admin | ResolveFinancialDiscrepancy | شاهد پرداخت مستقل، تمام شروط ثبت معتبر، اختیار مستقل رفع مغایرت و احراز تازه | ثبت تعیین تکلیف و جمع دقیق | PaymentDiscrepancyResolved | کمبود شروط یا تکراری حل‌نشده | AC-059، AC-080، AC-088 |
| 6 | Valid | Valid | عامل مجاز سازمان ثبت‌کننده یا Platform Super Admin | CorrectPayment | شاهد و دلیل و احراز تازه، اختیار مستقل BR-062، حفظ ارزش‌های قبلی و اعتبار نتیجه | رخداد اصلاحی و بازمحاسبه با داده جاری | PaymentCorrected | بازنویسی سابقه یا مجوز ناکافی | AC-060، AC-065، AC-083 |
| 7 | Valid | Voided | عامل مجاز سازمان ثبت‌کننده یا Platform Super Admin | VoidPayment | دلیل، شاهد و اختیار مستقل و احراز تازه | حفظ سابقه؛ خروج از جمع معتبر؛ ابطال مستقل از برگشت بانکی | PaymentVoided | حذف مستقیم یا احراز نامعتبر | AC-059، AC-060، AC-083 |
| 8 | Discrepancy | Voided | عامل مجاز سازمان ثبت‌کننده یا Platform Super Admin | VoidPayment | دلیل، شاهد و اختیار مستقل و احراز تازه | حفظ سابقه؛ خروج از جمع معتبر؛ ابطال مستقل از برگشت بانکی | PaymentVoided | حذف مستقیم یا احراز نامعتبر | AC-059، AC-060، AC-083 |
| 9 | SuspectedDuplicate | Voided | عامل مجاز سازمان ثبت‌کننده یا Platform Super Admin | VoidPayment | دلیل، شاهد و اختیار مستقل و احراز تازه | حفظ سابقه؛ خروج از جمع معتبر؛ ابطال مستقل از برگشت بانکی | PaymentVoided | حذف مستقیم یا احراز نامعتبر | AC-059، AC-060، AC-083 |

در گذارهای ۴ تا ۹، Backend اختیار مستقل همان اقدام و سازمان ثبت‌کننده یا مسیر Platform Super Admin را بررسی می‌کند. رفع مغایرت مجوز اصلاح یا ابطال ایجاد نمی‌کند. کاربر سازمان دیگر با اختیار `ReportFinancialDiscrepancy` و دسترسی جاری می‌تواند درباره پرداخت موجود گزارش ثبت کند. گزارش شواهد و رد ممیزی را حفظ می‌کند و گذار پرداخت، تغییر مبلغ یا بازمحاسبه مانده ندارد. `RecordFinancialDiscrepancy` در ردیف ۳ برای ثبت اولیه پرداخت بیرونی دارای مغایرت است. BR-062، BR-076، AC-060، AC-080.

## قیدهای بین چرخه‌ها

- ثبت موفق ADR-056 فقط پرونده ثبت‌شده می‌سازد. کفایت و آمادگی ارزیابی تصمیم مجاز جدا هستند. لغو یا خاتمه ارزیابی به‌تنهایی کفایت یا امکان خاتمه پرونده را ثابت نمی‌کند.
- رقابت ارسال، اصلاح، پس‌گیری، پایان نوبت یا پذیرش با وضعیت و اختیار لحظه اثر حل می‌شود. ارسال مقدم نسخه را حفظ می‌کند. اگر پس‌گیری یا پایان نوبت مقدم است، عمل تخصیص قبلی رد می‌شود. عمل مقدم معتبر و شواهد قبلی حفظ می‌شوند. تکلیف مدارک ضروری جدا باقی است. ADR-061، Q-023، Q-059، Q-062.
- گزارش تازه و پاسخ، مبلغ و پرداخت قبلی را تغییر نمی‌دهند. در صورت انتظار برای ارزیابی مجدد یا اصلاح و عدم امکان ادامه، مسئول مجاز فقط از مسیر لغو یا تعیین تکلیف معتبر با حفظ آثار استفاده می‌کند. تعیین تکلیف استثنای بدون قاعده تا تصمیم لازم متوقف است. ADR-063، Q-018، Q-037، Q-051.
- خاتمه دستی به همه درخواست‌های تعیین‌تکلیف‌شده، فقدان کار ضروری باز، مانده پرداخت‌نشده، مغایرت حل‌نشده، اعتراض معتبر باز یا در حال بررسی، و ثبت شواهد وابسته است. بازگشایی پرونده درخواست نهایی را خودکار باز نمی‌کند. ثبت اول معتبر در رقابت مالی یا اعتراض با خاتمه یا بازگشایی مبنای بررسی عمل بعد است. سازوکار فنی در Q-064. AC-065، AC-066.

[اختیارها](04-ROLES_PERMISSIONS.md)، [گردش](05-WORKFLOWS.md)، [پذیرش](09-ACCEPTANCE_CRITERIA.md)، [سؤال‌ها](10-OPEN_QUESTIONS.md)
