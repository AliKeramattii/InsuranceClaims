# فرهنگ داده منطقی TASK-024

هر بخش با L24 در [موجودی نگاشت](../27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md#موجودی-نگاشت-و-شمار-نامزدها) متناظر است. کلیدهای محلی با مالک، Tenant و والد در دامنه مربوط خوانده می‌شوند. یک شرط لازم با «۱»، امکان غیاب با «۰..۱»، تکرار با «۰..چند» و الزام تابع گذار/سیاست با «شرطی» آمده است. چندگانگی بین سطرها در ERD و K24-01 تا K24-07 تعیین می‌شود. ردیف‌های مالی L24-09/10/12/15/16 و قراردادهای وابسته بر مبنای ADR-139 تا ADR-142 تکمیل شدند. مقایسه تک‌سهمی L24-15 سابقه Stage B است. Ref و TypedRef نام قرارداد منطقی با نوع، مالک و دامنه معتبر است. روش فیزیکی PK/FK و ظرفیت Id/Ordinal/Generation به Phase 04 واگذار شده است.

طبقه‌های کاتالوگ برای وارسی AP-05 و سند ۱۳ هستند. T داده دامنه Tenant، G زمینه سازمان یا سیاست، A انتساب بازیگر، S حساس، F مالی دارای دسترسی مستقل و W شاهد محدود و قابل انتساب است. برچسب W حق مشاهده ایجاد نمی‌کند. فیلدهای مستندات، مالی و انتساب ممکن است در سیاست عملیاتی طبقه بسیار محدودتری بگیرند. نگهداری، Legal Hold، حذف و رضایت به مصوبه Q-057 وابسته‌اند. هیچ مرجعی در این فرهنگ حاوی داده مشتری، اطلاعات ورود یا نشانی دسترسی مستقیم به فایل نیست. [ماتریس دسترسی](../13-PROPOSED_DATA_ACCESS.md) · [H01–H03](TASK-022-DATA_DICTIONARY.md)

## مؤلفه‌های مشترک فیلد

| فیلد | نوع/چندگانگی | مالک، دامنه و شرط | طبقه |
| --- | --- | --- | --- |
| OwnerScope | TypedOwnerScope · ۱ | مرجع مالک و Tenant واقعی به حکم حوزه. در شروع کوشش بی‌دامنه، دامنه نامعلوم صریح است. | T |
| ParentRef | TypedParentRef · شرطی | فیلد والد در همه گروه‌های فرزند، با پابندی همان Tenant/Case/Request به حکم قید. | T |
| VersionOrdinal | Ordinal · شرطی | توالی یکتا در هر خانواده نسخه/تاریخ برای هر والد. | T |
| ActorEvidenceRef | Ref(H02) · شرطی | برای هر اثر یا تصمیم معتبر، Actor و سمت/زمینه از Backend و ثبت کارگر یا اپراتور واقعی. | A |
| EffectiveAt | UtcInstant · شرطی | زمان اثر یا آغاز/نتیجه کوشش. برای ثبت مالی مستقل از روز واقعی پرداخت است. | W |
| OperationId | Id · شرطی | برای پیوند اثر مشمول با شاهد، رسید، Outbox و C نتیجه. | W |
| OwnerProofRef | Ref(H01) · شرطی | منشأ، نسخه دقیق و دلیل/مدرک در هر گذار یا عمل مشمول. | W |
| ProcessingBasisRef | Ref(H03) · شرطی | گیت سیاست حقوقی در عمل مشمول است، شاهد قانونی مجوز دسترسی ایجاد نمی‌کند. | W |

RialInt یک مقدار صحیح دقیق با واحد IRR است. DateOnly روز تقویمی بدون منطقه زمانی است. UtcInstant زمان ثبت یا رخداد است. طبق AC-062، ۱۱ ریال در نمایش پیش‌فرض ۱٫۱ تومان است. زمان Pipeline و Provider و جمع دقیق قابل سرریز در Phase 04/09 بررسی می‌شوند.

## فیلدهای دامنه و ماندگاری

### L24-01 · ClaimRequest

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `RequestId` | Id | ۱ | هویت پایدار CLM در X01 | T |
| `CaseRef` | Ref(X01) | ۱ | CASE و دامنه مالک ثابت | T |
| `DestinationInsurerRef` | Ref(E12) | ۰..۱، لازم از تثبیت | ORG، مقصد مسلم برای ارجاع، تغییر پس از ارسال فقط با جانشین | G |
| `CurrentVersionRef` | Ref(ClaimVersion) | ۰..۱ | همان والد، نسخه مناسب مرحله و شاهد گذار | T |
| `CurrentState` | Code | ۱ | چرخه درخواست سند ۰۶، هم‌اثر با تاریخچه | T |
| `CurrentApprovedAmountRef` | Ref(ApprovedAmountVersion) | ۰..۱ | همان درخواست، غیاب یعنی تصویب معلوم در دست نیست | F |
| `RequestGeneration` | Generation | ۱ | شرط اثر مالی و تغییر در مرز CLM | W |
| `ReplacesRequestRef` | Ref(ClaimRequest) | ۰..۱ | اصل مستقل همان X01، منع خودپیوند/دور و حفظ آثار اصل | T |
| `ReplacementReasonRef` | ReasonRef | شرطی | علت و شاهد برای جانشین | W |

### L24-02 · ClaimVersion

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `ClaimVersionId` | Id | ۱ | هویت در RequestId و Scope | T |
| `VersionOrdinal` | Ordinal | ۱ | یکتا در درخواست | T |
| `DestinationInsurerRef` | Ref(E12) | شرطی | برای نسخه ثابت لازم و سازگار با والد | G |
| `CoverageRef` | TypedCoverageEvidenceRef | شرطی | CoverageId و شاهد ثابت منشأ/اعتبار CASE برای یک پوشش/بیمه‌نامه همان پرونده در Submit | T |
| `ClaimKind` | Code | شرطی | نوع خسارت مالی/جانی طبق BR-057 | T |
| `ApprovedReportVersionRef` | VersionRef(ASM) | شرطی | نسخه دقیق تأییدشده از همان پرونده برای Submit | S |
| `FrozenAt` | UtcInstant | ۰..۱ | برای X04 لازم، آغاز تغییرناپذیری | W |
| `SourceVersionRef` | Ref(ClaimVersion) | ۰..۱ | نسخه پیشین همان درخواست در اصلاح | T |
| `SubmissionEvidenceRef` | Ref(H01) | شرطی | برای تثبیت، حق و منبع و نسخه‌های لازم | W |

### L24-03 · ClaimVersionItem

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `VersionItemId` | Id | ۱ | هویت ارتباط در ClaimVersion | T |
| `SourceItemRef` | TypedVersionRef | ۱ | قلم واجد از منبع تأییدشده در همان X01/پوشش | S |
| `OriginEvidenceRef` | Ref(H01) | ۱ | منشأ انتساب مستقل از عنوان قلم | W |

### L24-04 · ClaimVersionDocument

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `BindingId` | Id | ۱ | هویت ارتباط در ClaimVersion | T |
| `DocumentVersionRef` | VersionRef(DOC) | ۱ | نسخه ثابت مجاز همان پرونده | S |
| `RelatedVersionItemRef` | Ref(ClaimVersionItem) | ۰..۱ | در ارجاع قلم، هم‌والد با Binding | S |
| `DisclosurePolicyRef` | PolicyRef | شرطی | سیاست و طبقه لازم هنگام عمل، حق تازه از AP-05 | W |

### L24-05 · ClaimTransition

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `TransitionId` | Id | ۱ | در Request، سابقه افزایشی | T |
| `TargetClaimVersionRef` | Ref(ClaimVersion) | شرطی | برای گذار نسخه‌دار مانند Submit یا UnderReview لازم و متعلق به همان والد | T |
| `FromState` | Code | ۰..۱ | در ایجاد می‌تواند غایب باشد | T |
| `ToState` | Code | ۱ | مطابق جدول گذار | T |
| `ActionCode` | Code | ۱ | فرمان مستقل مجاز CASE/CLM حسب اثر | W |
| `RelatedDecisionEvidenceRef` | Ref(H01) | شرطی | دلیل، مانع یا شاهد تعیین تکلیف طبق گذار | W |

### L24-06 · ReviewResponse

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `ResponseId` | Id | ۱ | هویت ثابت و قابل ارجاع | T |
| `ReviewTransitionRef` | Ref(ClaimTransition) | ۱ | یکتا برای گذار معتبر ورود به UnderReview | T |
| `ClaimVersionRef` | Ref(ClaimVersion) | ۱ | همان نسخه تثبیت‌شده متعلق به گذار و والد | T |
| `OutcomeCode` | Code | ۱ | Accepted یا یکی از چهار نتیجه مصوب دیگر | T |
| `ReasonRef` | ReasonRef | شرطی | همه نتیجه‌ها بجز پذیرش دلیل می‌خواهند | W |

### L24-07 · ApprovedAmountVersion

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `ApprovedAmountVersionId` | Id | ۱ | هویت پایدار نسخه در ClaimRequest | F |
| `AcceptedResponseRef` | Ref(ReviewResponse) | ۱ | پاسخ Accepted همان نسخه درخواست | F |
| `ApprovedAmountRial` | RialInt | ۱ | معلوم و بدون گردکردن، صفر مصوب مجاز | F |
| `PreviousApprovalRef` | Ref(ApprovedAmountVersion) | ۰..۱ | نسخه پیشین همان درخواست | F |
| `ChangeReasonRef` | ReasonRef | شرطی | هنگام تغییر تصویب | W |
| `AllocationEvidenceRef` | Ref(H01) | شرطی | شاهد دامنه و کفایت انتساب برای نتیجه وابسته | W |

### L24-08 · ApprovedShare

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `ApprovedShareId` | Id | ۱ | شناسه سهم در نسخه تصویب | F |
| `ClaimVersionItemRef` | Ref(ClaimVersionItem) | ۱ | همان درخواست و نسخه معتبر متناسب با پاسخ | F |
| `RecipientRef` | Ref(X02) | ۱ | شخص واجد همان X01 با شاهد تخصصی در موارد لازم | S |
| `ShareAmountRial` | RialInt | ۱ | مبلغ دقیق سهم، قواعد تخصصی مقدار و تخصیص باز | F |
| `EligibilityEvidenceRef` | Ref(H01) | ۱ | منشأ گیرنده و اعتبار در زمان اثر، Q-051 | W |

### L24-09 · PaymentRecord

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `PaymentId` | Id | ۱ | هویت ثابت اثر بیرونی در مدل متعارف CLM | F |
| `ClaimRequestRef` | Ref(ClaimRequest) | ۱ | والد ثابت و یگانه در X01، همه قلم‌ها و نسخه‌ها در همان درخواست | F |
| `PrimaryRecipientRef` | Ref(X02) | ۱ | مرجع جاری زیان‌دیده اصلی احرازشده همان درخواست. در حالت Valid با نسخه اثر جاری سازگار است. تخصیص خارج از این گیرنده در مسیر عادی رد می‌شود. | S |
| `RecordingOrganizationRef` | Ref(E12) | ۱ | سازمان مبدأ ثابت برای REV-019 | G |
| `OriginalActorRef` | Ref(H02) | ۱ | عامل اصلی منتسب به ثبت | A |
| `CurrentEffectVersionRef` | Ref(PaymentVersion) | ۱ | نسخه جاری هم‌والد، در هر برش در صورت Valid تنها اثر قابل جمع، نسخه Void جاری از جمع خارج است | F |

### L24-10 · PaymentVersion

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `PaymentVersionId` | Id | ۱ | هویت ثابت در PaymentRecord و نسخه همان والد | F |
| `EffectState` | Code | ۱ | Valid، SuspectedDuplicate، Discrepancy یا Voided | F |
| `EffectAmountRial` | RialInt | شرطی | برای Valid لازم و مثبت، داده ناقص فقط در بررسی | F |
| `ActualPaymentDate` | DateOnly | شرطی | روزی مستقل از زمان ثبت، لازم برای Valid | F |
| `PaymentOriginCode` | Code | شرطی | منشأ تاییدپذیر طبق BR-061 | F |
| `PayerScopeRef` | TypedRef | شرطی | دامنه مرجع پرداخت‌کننده را مالک از شاهد تعیین می‌کند، Q-024 | F |
| `ExternalReferenceKind` | Code | شرطی | برای Valid نوع معتبر در دامنه پرداخت‌کننده لازم است. کاتالوگ معتبر Q-024 باز است. | F |
| `ExternalReferenceValue` | ProtectedReferenceValue | شرطی | برای Valid مقدار معتبر در دامنه پرداخت‌کننده لازم است. مشابهت به‌تنهایی یکتایی تجاری ایجاد نمی‌کند. | S |
| `PaymentEvidenceRef` | Ref(H01) | شرطی | شاهد نسخه‌دار برای Valid لازم، در مغایرت تابع شواهد و حق گزارش. از نوع/مقدار مرجع و TechnicalReceipt مستقل است. | S |
| `ApprovedAmountVersionRef` | Ref(ApprovedAmountVersion) | شرطی | برای Valid نسخه دقیق تصویب همان درخواست لازم. سهم تخصیص عضو همین نسخه است و با تغییر تصویب بازنویسی نمی‌شود. | F |
| `RecipientAtEffectRef` | Ref(X02) | شرطی | برای Valid دقیقاً یک نقش و طرف معتبر CASE در همان درخواست با شاهد H01 و سازگار با سرآیند جاری. نسخه تاریخی حفظ می‌شود. | S |
| `PreviousEffectRef` | Ref(PaymentVersion) | ۰..۱ | هم‌والد، برای اصلاح/ابطال/رفع دارای سابقه | F |
| `ChangeKind` | Code | ۱ | ثبت/اصلاح/ابطال/رفع اثر طبق گذار مصوب | W |
| `ReasonAndProofRef` | Ref(H01) | شرطی | REV-019 و مغایرت برابر قواعد و حق جاری | W |

### L24-11 · Discrepancy

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `DiscrepancyId` | Id | ۱ | هویت CLM در Request | F |
| `ClaimRequestRef` | Ref(ClaimRequest) | ۱ | همان دامنه مالی و موانع | F |
| `PaymentRef` | Ref(PaymentRecord) | ۰..۱ | برای گزارش روی پرداخت موجود لازم و همان درخواست | F |
| `CurrentVersionRef` | Ref(DiscrepancyVersion) | ۱ | آخرین نسخه معتبر همان مغایرت | W |

### L24-12 · DiscrepancyVersion

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `DiscrepancyVersionId` | Id | ۱ | هویت در والد، افزایشی | W |
| `CategoryCode` | Code | ۱ | منشأ BR-076، داده حساس خام خارج از رخداد | F |
| `DispositionCode` | Code | ۱ | پیگیری باز/تعیین تکلیف معتبر، بدون گسترش گردش مصوب | W |
| `ReportedOnEffectRef` | Ref(PaymentVersion) | ۰..۱ | وقتی مغایرت مربوط به اثر دقیق است | F |
| `ResolutionEffectRef` | Ref(PaymentVersion) | شرطی | فقط اگر رفع اثر مالی مستقل داشته باشد | F |
| `ApprovalChangeEvidenceRef` | Ref(H01) | شرطی | برای اختلاف ناشی از تغییر مبلغ، دلیل و پیوند نسخه تصویب قبل و بعد و برش اثرهای تاریخی همان درخواست. Actor واقعی در H02. | W |
| `EvidenceRef` | Ref(H01) | ۱ | شاهد گزارش یا رفع، همراه دلیل و Actor واقعی | W |

### L24-13 · Objection

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `ObjectionId` | Id | ۱ | هویت CLM در درخواست | T |
| `ClaimRequestRef` | Ref(ClaimRequest) | ۱ | سازگار با والد نسخه پاسخ | T |
| `TargetResponseRef` | Ref(ReviewResponse) | ۱ | پاسخ ثابت در همان درخواست و نسخه | S |
| `CurrentVersionRef` | Ref(ObjectionVersion) | ۱ | نسخه معتبر همان اعتراض | T |

### L24-14 · ObjectionVersion

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `ObjectionVersionId` | Id | ۱ | هویت نسخه در اعتراض | T |
| `StatusCode` | Code | ۱ | باز یا در بررسی و نتیجه معتبر طبق سیاست، Q-018 تکمیل نشده | T |
| `ReasonRef` | ReasonRef | ۱ | دلیل ثبت یا تعیین تکلیف | W |
| `AvailableEvidenceRef` | Ref(H01) | ۰..۱ | شاهد موجود و مبنای تخصصی فقط در صورت احراز | S |

### L24-15 · AllocationA (مقایسه تاریخی)

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `ApprovedShareRef` | Ref(ApprovedShare) | شرطی | ستون بدیل A تاریخی در PaymentVersion، یک سهم برای هر اثر Valid، مبلغ همان اثر | F |

### L24-16 · PaymentAllocation (B محدودشده)

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `PaymentAllocationId` | Id | ۱ | هویت جزء یکتا در PaymentVersion، هر جزء در یک نسخه دقیق و بدون دوباره‌شماری | F |
| `PaymentVersionRef` | Ref(PaymentVersion) | ۱ | اثر ثابت و همان دامنه | F |
| `ApprovedShareRef` | Ref(ApprovedShare) | ۱ | سهم قطعی نسخه تصویب اثر. از سهم، قلم همان نسخه درخواست و گیرنده اصلی هم‌دامنه حل می‌شوند. | F |
| `AllocationAmountRial` | RialInt | ۱ | جزء مثبت اثر Valid و دقیق به ریال. جمع یک یا چند جزء برابر مبلغ همان اثر و کنترل در مرز Commit است. | F |

هر نسخه Valid یک یا چند تخصیص دارد. نسخه نامؤثر می‌تواند بدون تخصیص معتبر بماند. تخصیص‌های نسخه معتبر قبلی پس از اصلاح یا ابطال فقط به‌عنوان تاریخچه قابل ارجاع‌اند. اگر هویت قلم عوض شود، سابقه از ApprovedShareRef تاریخی حل می‌شود و مانده قلم جاری بدون شاهد پیوند معتبر نامعین است. تغییر قلم یا بازتخصیص خارج از مسیر مصوب باز است.

### L24-17 · CfgTarget

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `TargetRef` | TenantOrPlatformScope | ۱ | هدف تنظیم صریح و سازگار با ORG | G |
| `DraftGeneration` | Generation | ۰..۱ | برای کار در پیش‌نویس و تعارض Publish | T |
| `DraftBaseVersionRef` | Ref(CfgSnapshot) | ۰..۱ | پایه هم‌هدف، نسخه معتبر برای Publish | T |
| `DraftBrandValues` | TypedBrandValues | ۰..۱ | مؤلفه‌های مصوب رنگ/نام/قلم و دارایی طبق سند ۱۲ و AP-10 | T |
| `ActiveSnapshotRef` | Ref(CfgSnapshot) | ۰..۱ | نسخه کامل هم‌هدف در نشر فعال | T |

### L24-18 · CfgSnapshot

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `SnapshotId` | Id | ۱ | نسخه نشر در هدف، ثابت و کامل | T |
| `BrandValues` | TypedBrandValues | ۱ | همه اجزای معیار مصوب در Snapshot کامل | T |
| `AssetVersionRef` | TypedAssetVersionRef | ۰..چند | نسخه دارای شاهد اعتبار هم‌هدف، بدون URL خصوصی | S |
| `PublicationKind` | Code | ۱ | نشر یا Reset/Rollback به‌عنوان نشر تازه | W |
| `SourceSnapshotRef` | Ref(CfgSnapshot) | شرطی | منشأ دقیق Rollback، هم‌هدف | T |
| `ValidationEvidenceRef` | Ref(H01) | ۱ | آزمون دارایی و اعتبار نسخه پیش از Pointer | W |

### L24-19 · FeatureFlag

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `FlagKey` | BoundedCode | ۱ | کلید پایدار قابلیت در دامنه هدف | G |
| `ScopeRef` | TenantOrPlatformScope | ۱ | دامنه و سیاست مستقل از برند | G |
| `CurrentFlagVersionRef` | Ref(FeatureFlagVersion) | ۱ | نسخه هم‌والد با تصمیم معتبر | G |

### L24-20 · FeatureFlagVersion

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `FlagVersionId` | Id | ۱ | هویت تغییر معتبر در Flag | G |
| `FlagValue` | TypedFlagValue | ۱ | مقدار طبق تعریف نسخه‌دار و مصوبه قابلیت | G |
| `FlagPolicyRef` | PolicyRef | ۱ | نسخه سیاست و شاهد حق مستقل تغییر | W |
| `ChangeReasonRef` | ReasonRef | شرطی | مطابق نوع تغییر و AUD CFG-02 | W |

### L24-21 · Notification

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `NotificationId` | Id | ۱ | هویت گیرنده و رویداد در NTF | T |
| `EventRef` | Ref(OutboxEvent) | ۱ | رویداد معتبر، نسخه و scope از مالک | W |
| `RecipientRef` | TypedRecipientRef | ۱ | گیرنده حل‌شده از سرور و دسترسی جاری | A |
| `ResourceContractRef` | TypedSourceRef | ۱ | برای بازکردن با ارزیابی جدا | T |
| `DisplayState` | Code | ۱ | وضعیت نمایش در حدود حق گیرنده | T |
| `MessageTemplateRef` | PolicyRef | ۱ | نسخه محتوا و کمینه‌سازی کانال | W |

### L24-22 · DeliveryAttempt

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `DeliveryAttemptId` | Id | ۱ | هویت کوشش در اعلان | W |
| `ChannelCode` | Code | ۱ | فقط کانال مجاز، انتخاب نهایی باز | T |
| `ResultCode` | Code | ۱ | معلوم، خطا، توقف یا نامعلوم با شاهد | W |
| `ExternalCorrelationRef` | OpaqueReference | ۰..۱ | مرجع تطبیق کمینه، بدون متن یا اعتبارنامه | W |
| `NextEligibleAt` | UtcInstant | ۰..۱ | زمان فنی برای Retry مجاز؛ پنجره باز | W |
| `RightEvidenceRef` | Ref(H01) | شرطی | شاهد بررسی گیرنده و سیاست قبل کوشش | W |

### L24-23 · AuditEnvelope

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `AuditEventId` | Id | ۱ | شناسه یکتا، رکورد افزایشی AUD | W |
| `AuditKind` | Code | ۱ | یکی از شناسه‌های سند ۲۱ | W |
| `EvidenceClass` | Code | ۱ | A/B/C مطابق کاتالوگ و عمل | W |
| `OperationId` | Id | ۱ | هم‌بستگی با اثر، هدف و زمینه | W |
| `AttemptId` | Id | ۱ | هم‌بستگی C با همان کوشش و B در صورت نیاز | W |
| `ResourceEvidenceRef` | TypedSourceRef | شرطی | مالک حقیقت و نسخه واقعی، برای هدف شناخته‌شده لازم | W |
| `OutcomeCode` | Code | شرطی | برای نتیجه C، شامل ناقص یا نامعلوم حسب رخداد | W |
| `EvidencePolicyRef` | PolicyRef | ۱ | نسخه طبقه/سیاست، شاهد انتساب و محدودیت دید | W |

### L24-24 · TechnicalReceipt

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `ScopedKey` | TechnicalKey | ۱ | عمل، Actor، Context، مالک، Resource و کلید، یکتا در همان دامنه | W |
| `Fingerprint` | Digest | ۱ | اثر مؤثر عادی‌سازی‌شده طبق IP، بدون داده خام حساس | W |
| `EffectReference` | TypedSourceRef | ۱ | نسخه اثر همان Commit | W |
| `RecordedAt` | UtcInstant | ۱ | زمان دوام اثر، انقضا طبق سیاست تعیین‌نشده | W |

### L24-25 · OutboxEvent

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `EventId` | Id | ۱ | شناسه یکتا مالک و دامنه | W |
| `SourceEffectRef` | TypedSourceRef | ۱ | نسخه ثبت‌شده در تراکنش اثر | W |
| `StreamVersionRef` | VersionRef | ۱ | نسخه ترتیب برای همان مرجع | W |
| `EventTypeRef` | PolicyRef | ۱ | نوع و نسخه قرارداد کوچک و ثابت | W |
| `DeliveryIntentCode` | Code | ۱ | مقصد منطقی دارای مسیر مجاز، بدون حق افشا | W |
| `DispatchState` | Code | ۱ | قابل تطبیق با کوشش و نتیجه نامعلوم | W |
| `NextEligibleAt` | UtcInstant | ۰..۱ | موقعیت فنی صف، پنجره باز | W |

### L24-26 · ConsumptionWitness

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `ConsumerRef` | TypedConsumerRef | ۱ | قرارداد یکتا برای مصرف‌کننده مجاز | W |
| `EventAndVersionRef` | TypedEventVersionRef | ۱ | همان scope/version و نسخه جریان، یکتایی در مصرف‌کننده | W |
| `AppliedEffectOrCheckpointRef` | TypedSourceRef | ۱ | مرز اتمیک با نتیجه داخلی یا تصمیم عدم اعمال مجاز | W |

### L24-27 · ExportJob

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `ExportJobId` | Id | ۱ | هویت کار خصوصی، IP-06 دامنه جدا | T |
| `RequestActorRef` | Ref(H02) | ۱ | زمینه عامل واقعی، scope مشتق از Backend | A |
| `FilterAndFormatRef` | TypedExportSpec | ۱ | فیلتر و قالب محدود و نسخه‌دار، بدون دامنه ادعایی Client | T |
| `SourceCutRef` | TypedCutRef | ۱ | منابع و Watermark هنگام تولید مجاز | W |
| `JobState` | Code | ۱ | صف، تولید، آماده یا شکست با گذار اثر معتبر | T |
| `PrivateOutputRef` | TypedPrivateObjectRef | شرطی | نسخه بایت خصوصی فقط اگر آماده و دارای شاهد | S |
| `GenerationEvidenceRef` | Ref(H01) | شرطی | حق تولید، دامنه و نتیجه؛ تحویل حق تازه می‌خواهد | W |

### L24-28 · FinanceRead

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `AuthorizedRequestRef` | Ref(ClaimRequest) | ۱ | حد درخواست و سهم‌هایی که بیننده حق دید دارد | F |
| `ApprovalsAndEffectsCutRef` | TypedCutRef | ۱ | تصویب جاری، اثرهای جاری Valid و نسخه و نگاشت تاریخی اجزا در همان برش CLM | W |
| `FinancialValues` | TypedFinancialView | ۱ | جمع اثر Valid یک‌بار، مانده علامت‌دار، کسری/مازاد جدا در کل و سهم مجاز، نامعینی و مانع حل‌نشده طبق BR-063/076 | F |
| `ProjectionWatermarkRef` | TypedCutRef | ۰..۱ | RPT برای تازگی نمای بازساختنی | W |

### L24-29 · RestoreManifest

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `RestoreRunId` | Id | ۱ | شناسه اجرای مجاز ایزوله | W |
| `AuthorizedScopeRef` | TypedRestoreScopeRef | ۱ | دامنه Tenantها و داده‌های وابسته طبق AP-11 | W |
| `ConsistentRecoveryPointRef` | TypedCutRef | ۱ | نقطه برش و محیط بازیابی | W |
| `IsolationEvidenceRef` | Ref(H01) | ۱ | شاهد جداسازی محیط و اختیار اپراتور | W |
| `ReconciliationState` | Code | ۱ | نتیجه و مانع رفع توقف، جزئیات مجوز آزادسازی باز | W |

### L24-30 · RestoreWitness

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `WitnessId` | Id | ۱ | هویت در RestoreRun و نوع/مالک/نسل | W |
| `OwnerScope` | TypedOwnerScope | ۱ | صاحب حقیقت و دامنه، سازگار با مجوز Restore | W |
| `WitnessCategory` | Code | ۱ | نسخه/بایت/کلید/حق/مالی/Audit/Receipt/Intent/مصرف | W |
| `ProtectedEvidenceRef` | TypedOwnerEvidenceRef | شرطی | برای حاضر بودن شاهد، مرجع نسخه ثابت و بررسی مالک، در CLM شامل تعلق و جمع تخصیص‌های همان اثر، مراجع تصویب و مانع مالی و تطبیق Receipt/Audit/Outbox | W |
| `ReconciliationResult` | Code | ۱ | تطبیق یا شکاف و محدوده اثر، بسته‌ماندن مسیر وابسته | W |

### L24-31 · OwnerPolicyEvidence

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `FieldPolicyVersionRef` | PolicyRef | ۱ | حل نسخه تاریخی و معنای فیلد | W |
| `VariableClassification` | Code | شرطی | طبقه محتوای نسخه پرونده یا فایل وقتی متغیر است | S |
| `PurposeOperationRecipientRef` | TypedAccessEvidence | شرطی | عمل، گیرنده، هدف و منشأ در مرز لازم | W |
| `CurrentRightEvidenceRef` | Ref(H01) | شرطی | شاهد زمان اثر یا شروع افشا، AP-05 و H02 | W |
| `LegalBasisAndRetentionRef` | Ref(H03) | شرطی | فقط طبق سیاست مصوب، Q-057 باقی است | W |

### L24-32 · ClosureWitness

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `CaseAndGenerationRef` | Ref(X01)/Generation | ۱ | نسل CASE و نسل درخواست‌های مؤثر هنگام مرز اثر | W |
| `OwnerBlockerRefs` | TypedOwnerRefs | ۰..چند | شواهد وابسته CLM/DOC/ASM و وضعیت و نسل | W |
| `BlockerAndUnknownSummary` | TypedClosureView | ۱ | تعیین تکلیف، تعهد، مانده کل و قلم، اعتراض، مانع بررسی مالی و مغایرت و نامعینی با مراجع نسخه در همان برش | T |

### L24-34 · OperationAndCut

| فیلد | نوع | چندگانگی | منشأ، قید و شاهد | طبقه |
| --- | --- | --- | --- | --- |
| `OperationAttemptRef` | OperationId/AttemptId | ۱ | شناسه هم‌بستگی اثر و شاهد | W |
| `SourceVersionsAndWatermarkRef` | TypedCutRef | ۱ | نسخه هر منبع و نقطه قابل تطبیق | W |

## قراردادهای بازاستفاده

L24-35 یک مؤلفه مشروط از L24-25 برای چند قصد مستقل است. `DestinationContractRef` نوع‌دار و لازم، `EventVersionRef` هم‌دامنه و لازم، `IntentState` نتیجه و وضعیت کوشش، و `DueAt` زمان در صورت Retry مجاز را بیان می‌کنند. مصرف و نوسازی با همان قید K24-06 است. نسبت میان ردیف مستقل یا مقدار محدود نوع‌دار در Phase 04 و TASK-025 شاهد می‌خواهد.

L24-33 مصرف X01/X02/X03/X04، E24/E25 و نسخه مصوب DOC/ASM را در دامنه صاحب حقیقت نگه می‌دارد. X03 شامل نسخه تحویل، CaseRef، بیمه‌گر ثبت‌کننده، مقصد کارگزاری و وضعیت است. X04 نسخه تثبیت‌شده درخواست، CaseRef، بیمه‌گر مقصد و وضع ارجاع است. Inventories IAM/ORG/CASE/DOC/ASM با تعهد مصرف در مدل جدید حاضرند. دسترسی به X01 یا X02 به‌تنهایی حق ارجاع، فایل یا امور مالی ایجاد نمی‌کند. AP-05 بر هر عمل و فیلد فعال است. [قراردادهای منبع](../26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md#دامنه-و-قواعد-کلید)

L24-15 شاهد مقایسه تاریخی است. L24-16 تنها واسط منتخب و با مالک و طرف‌های موجود هم‌دامنه است. کلید Idempotency در L24-24، مستقل از هویت داخلی و مرجع تجاری است. مصادیق مرجع معتبر، یکتایی تجاری، احراز تخصصی گیرنده و قواعد حل اختلاف بازند. [مصوبات Stage C](../11-DECISIONS.md#adr-139--انتخاب-b-محدودشده-برای-تخصیص-پرداخت)

