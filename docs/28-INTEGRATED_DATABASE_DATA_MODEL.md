# مدل منطقی و ERD تلفیقی InsuranceClaims

**TASK-025 · مدل جاری ۷۹ نامزد با D03/D07 مستقل و اصلاحیه منطقی ADR-169 · پذیرش خط مبنای داده باز است.**

مرجع مؤثر طراحی Requirements V1.0 و Architecture V1.0 با اصلاحیه مستقل V1.1 در قلمرو ماتریس جانشینی است. نامزد اول مرجع مرکب scoped است. شکل مکمل به شرط اثبات هم‌ارزی تعلق و قید در Phase 04 قابل ارزیابی است. انتخاب کلید و قید فیزیکی، موتور و Provider طبق FE-05 و ADR-138 در مقصد باقی است. [نامزد تاریخی ناقص R02](29-DATABASE_BASELINE-CANDIDATE-R02.md) · [مجوز Stage F](11-DECISIONS.md#adr-155--مجوز-stage-f-و-تثبیت-مبنای-منطقی-۷۹-جدول) · [شواهد Stage D](tasks/TASK-025-CORRECTIVE-REVISION.md) · [شواهد پذیرفته‌شده Stage E](../PROGRESS.md#stage-e--اصلاح-چهار-یافته-task-025) · [اصلاحیه جاری Q-024](11-DECISIONS.md#adr-169--تصویب-و-اعمال-اصلاحیه-منطقی-گزینه-b-در-q-024)

در Stage F فقط ارجاع نسخه جاری و این توضیح افزوده شد؛ موجودی، قراردادها و نمودارها تغییر نکردند. شمار جاری **۱۲ نمای ERD و ۱۴۱ رابطه متنی/جدولی** است؛ ۱۳۹ شمار Stage D بود و دو تصریح مبتنی بر قرارداد موجود در Stage E به آن افزوده شد: `Participant → CoverageRecord : covered_participant` و `Organization → HandoffRef : brokerage_destination`. این تفاوت تعداد نامزد جدول را تغییر نمی‌دهد. هفت اصلاح R-C01..07 با پذیرش محدود ADR-153/154 ورودی نسخه جاری‌اند. [احراز و حدود وارسی Stage F](tasks/TASK-025-STABILIZATION-REVIEW.md#تطبیق-هدفمند-مدل)

## موجودی یکتا

H هویت مشترک، G پلتفرم، O سازمان، T Tenant مالک و S اشتراک محدود است. ستون سهم به ترتیب **پیش از D01 / مبنای پس از D01 / بدیل تحقق هر دو D03 و D07** است. ۲۵ ردیف E فرض محافظه‌کارانه‌اند. سطرهای ۲۶ با شماره خط واقعی مدل و اقلام L24 با شناسه منبع درج شده‌اند. والد کامل، فرض Index، نسخه سیاست، مبنای نگهداری و مسیر شواهد در فرهنگ و ردیابی آمده‌اند. [فرهنگ](tasks/TASK-025-DATA_DICTIONARY.md) · [ردیابی](tasks/TASK-025-TRACEABILITY.md)

### IAM، ORG و حق شخصی CASE

| منبع | قلم | مالک و دامنه | کلید منطقی و والد/نسخه | نوع | سهم | علت تفکیک یا نگاشت | قید و مقصد |
| --- | --- | --- | --- | --- | --- | --- | --- |
| [E01](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | Account | IAM · H | AccountId یکتا در IAM. یک حساب می‌تواند چند Credential، نشست و عضویت مستقل داشته باشد. | پایه | 1/1/1 | ایجاد/فعال، تعلیق، بازیابی یا لغو. حساب فردی و مستقل از حقوق. | K-01/05/06/09 · Phase 04/06/09 حسب شاهد |
| [E02](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | Person | IAM · H | PersonId یکتا در IAM. شخص می‌تواند با شاهد مستقل حتی پیش از ایجاد حساب شناخته شود. | پایه | 1/1/1 | مرجع پایدار شخص و سابقه اصلاح معتبر. شخص ثبت‌شده در پرونده منشأ خودش را دارد. | K-01/07 · Phase 04/06/09 حسب شاهد |
| [E03](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | AccountPersonLink | IAM · H | AccountPersonLinkId و دو انتساب ثابت. هر لینک یک حساب و یک شخص دارد. تعداد لینک‌های تاریخی برای هر سو ۰..* است. | واسط | 1/1/1 | در صورت وجود شاهد، بررسی/تأیید/اصلاح یا ابطال. FR-036 یک حساب اصلی برای هر شخص را در نتیجه حل‌شده لازم می‌داند. حالت Pending و تاریخچه حد ۱:۱ ندارند. کلید یکتایی فیزیکی یا ادغام خودکار از این الزام استنتاج نمی‌شود. | K-01/05/07 · Phase 04/06/09 حسب شاهد |
| [E04](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | PhoneCredential | IAM · H | PhoneCredentialId پایدار برای هر Binding. هر Binding یک حساب و حساب ۰..* Binding تاریخی دارد. منظور از Bindings جاری، مجموعه منتخب سیاست ورود است. | پایه | 1/1/1 | تأیید، استفاده، تعارض/تعویض، ابطال. شماره قبل از بستن Binding در Challenge قابل بررسی است. | K-01/05/09 · Phase 04/06/09 حسب شاهد |
| [E05](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | StaffCredential | IAM · H | StaffCredentialId و LoginIdentifierKey در قلمرو ورود معتبر. هر عامل به یک حساب فردی برمی‌گردد. | پایه | 1/1/1 | انتساب، تنظیم یا تغییر معتبر گذرواژه، تعلیق/Reset/ابطال با حفظ سابقه کمینه. سیاست تعداد شناسه‌های جاری باز است. | K-05/06 · Phase 04/06/09 حسب شاهد |
| [E06](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | AuthenticationChallenge | IAM · H یا G | ChallengeId و نسل در هدف/گیرنده/زمینه ثابت. حساب قبل از حل ورود یا ثبت اولیه اختیاری است. | فنی | 1/1/1 | صدور، ارسال مجدد، مصرف یک‌بار، انقضا یا باطل‌شدن. شاهد عامل، محدود و موقت است. | K-05/09 · D08 · Phase 04/06/09 حسب شاهد |
| [E07](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | RecoveryRequest | IAM · H یا G | RecoveryRequestId با حساب هدف، در صورت احراز مرجع. حساب می‌تواند چند درخواست تاریخی داشته باشد. | پایه | 1/1/1 | ایجاد کم‌افشا، بررسی مستقل، رد/تعارض، تکمیل یا ابطال. درخواست‌های پیشین طبق سیاست باطل می‌شوند. | K-05/07/09 · Phase 04/06/09 حسب شاهد |
| [E08](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | ReferenceSession | IAM · H یا G | SessionId داخلی و نسل هم‌بسته با AccountId و Context. هر نشست یک حساب و دقیقاً یک زمینه دارد. | فنی | 1/1/1 | صدور، فعالیت معتبر، چرخش/تعویض زمینه، انقضا یا ابطال. مرجع Cookie جدا از شناسه ممیزی است. | K-06/09 · D08 · Phase 04/06/09 حسب شاهد |
| [E09](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | FreshAuthentication | IAM · H یا G | FreshAuthId وابسته به یک نشست و نسل و یک عمل یا دامنه مصوب. نشست ۰..* شواهد تازه دارد. | فنی | 1/1/1 | صدور پس از عوامل معتبر، انقضا یا ابطال با تغییر نسل/حق مربوط. | K-06/09 · D08 · Phase 04/06/09 حسب شاهد |
| [E10](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | PlatformRoleGrant | IAM · G | PlatformGrantId، حساب و کد نقش پلتفرمی. سابقه اعطاهای هر حساب ۰..*. | واسط | 1/1/1 | اعطا، تعلیق/لغو و بازگردانی فقط از مسیر حاکمیتی معتبر. | K-06/08 · Phase 04/06/09 حسب شاهد |
| [E11](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | PlatformAuthorityDecision | IAM · G | AuthorityDecisionId، نامزد و نوع تصمیم. حالت Bootstrap به قلمرو پلتفرم محدود است. | نسخه/تاریخچه | 1/1/1 | تأیید و نتیجه Bootstrap، اعطای بعدی، Recovery یا لغو همراه با استناد مستقل حسب عمل. بستن Bootstrap با اعطای موفق نخست. | K-06/08 · Phase 04/06/09 حسب شاهد |
| [E12](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | Organization | ORG · O | OrganizationId و نوع معتبر Brokerage یا InsuranceCompany. نام و مسیر ویژگی کسب‌وکارند. | پایه | 1/1/1 | Active، Suspended، Inactive. سابقه علت و نوع تعلیق محفوظ. | K-01/02/04 · D07 · Phase 04/06/09 حسب شاهد |
| [E13](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | BrokerageTenant | ORG · T | TenantId و کلید جایگزین OrganizationId کارگزاری در نگاشت منطقی دامنه. هر Tenant یک کارگزاری دارد، هر سازمان حداکثر یک Tenant کارگزاری در مدل V1 دارد. | پایه | 1/1/0 | دامنه فعال برای کارگزاری مؤثر و نگاشت ثابت برای منابع ثبت‌شده. وضعیت دسترسی از سازمان و سیاست جاری به دست می‌آید. | K-01/02/09 · D07 · Phase 04/06/09 حسب شاهد |
| [E14](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | Membership | ORG · O | MembershipId و زوج حساب/سازمان برای تشخیص رابطه منطقی. هر سو ۰..* عضویت تاریخی می‌گیرد. | واسط | 1/1/1 | Active، Suspended، Inactive و سابقه اعتبار. روش ثبت عضویت دوباره در پیشنهادهای باز آمده است. | K-03/09 · Phase 04/06/09 حسب شاهد |
| [E15](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | OrganizationRole | ORG · O | RoleId در OrganizationId و مرجع نوع نقش مصوب. یک نقش می‌تواند ۰..* اعطای سازمانی داشته باشد. | پایه | 1/1/1 | تعریف/نسخه معتبر، مدیریت طبق سیاست همان نوع سازمان. نوع پلتفرمی و طرف پرونده از این مسیر اعطا نمی‌شوند. | K-03 · Phase 04/06/09 حسب شاهد |
| [E16](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | Permission | ORG · O | PermissionId و معنای عمل در قرارداد نسخه‌دار اختیار سازمانی. شناسه و دامنه تصمیم را قابل ارجاع می‌کنند. | پایه | 1/1/1 | دامنه عمل، امکان تفویض جداگانه و قیود سیاست. شناسه عمل به‌تنهایی اعطا نیست. | K-03 · Phase 04/06/09 حسب شاهد |
| [E17](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | RolePermission | ORG · O | RolePermissionId یا زوج نقش/اختیار در نسخه مرجع. N:M نقش و اختیار در سازمان سازگار. | واسط | 1/1/1 | عضویت عمل در نسخه تعریف، سابقه مرجع تغییر و اثر ابطال در ارزیابی جاری. | K-03 · Phase 04/06/09 حسب شاهد |
| [E18](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | MembershipRoleGrant | ORG · O | RoleGrantId، هر اعطا به یک عضویت و یک نقش در همان سازمان. عضویت ۰..* نقش هم‌زمان طبق سیاست. | واسط | 1/1/1 | اعطا، تغییر/انقضا، تعلیق یا لغو با شاهد سقف تفویض. | K-03/09 · Phase 04/06/09 حسب شاهد |
| [E19](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | Delegation | ORG · O | DelegationId، اعطاکننده/گیرنده، عمل و دامنه در همان سازمان. هر عضویت ۰..* ورودی و خروجی دارد. | واسط | 1/1/1 | اعطا، محدودسازی، انقضا/لغو. اجرای عمل و تفویض آن دو حق مستقل‌اند. زنجیره یا سقف جزئی تابع مصوبه مربوط. | K-03/09 · Phase 04/06/09 حسب شاهد |
| [E20](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | OrganizationRelationship | ORG · O,S | OrganizationRelationshipId، نقش‌های ثابت Brokerage و InsuranceCompany. تاریخچه برای یک زوج ممکن است چند بازه داشته باشد. | واسط | 1/1/1 | پیشنهاد/انتظار، فعال با دو تأیید معتبر، تعلیق یا پایان با حفظ تاریخچه. | K-04 · Phase 04/06/09 حسب شاهد |
| [E21](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | RelationshipApproval | ORG · O,S | RelationshipApprovalId، رابطه و نسخه/پیشنهاد، سمت و تصمیم. هر رابطه ۰..* شاهد دارد. | نسخه/تاریخچه | 1/1/1 | ثبت مستقل هر سوی دارای اختیار. شاهد سمت دیگر یا نسخه دیگر جانشین آن نمی‌شود. | K-04/08 · Phase 04/06/09 حسب شاهد |
| [E22](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | OngoingWorkGrant | ORG · O,S | OngoingWorkGrantId، رابطه، مرجع دقیق کار و عمل، ذی‌نفع سازمانی و دامنه. | واسط | 1/1/1 | تصمیم انسانی مستدل و مدت معتبر، انقضا یا لغو. مالک کار دامنه جاری را کنترل می‌کند. جزئیات تفویض Q-042/045–047 باز است. | K-02/04/09 · Phase 04/06/09 حسب شاهد |
| [E23](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | SubscriptionRecord | ORG · O | SubscriptionRecordId، سازمان کارگزاری و نسخه سابقه. کارگزاری ۰..* سابقه دارد و چرخه دسترسی هر دو نوع سازمان مستقل است. | نسخه/تاریخچه | 1/1/1 | تاریخ شروع و پایان، وضعیت و تغییر دستی مصوب با Actor و علت. وضعیت، دوره و رسیدن به پایان دوره جدا از وضعیت دسترسی‌اند. | K-03/08 · Phase 04/06/09 حسب شاهد |
| [E24](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | PersonalCaseGrant | CASE · T,S | PersonalCaseGrantId در OwnerTenantId و یک پرونده. حساب و انتساب طرف در حالت بررسی می‌توانند حل‌نشده باشند. یک پرونده ۰..* پیوند مستقل دارد. | واسط | 1/1/1 | PendingVerification، نتیجه تأیید یا رفع اختلاف، لغو/اصلاح با نسخه و شاهد مالک. حق مؤثر، حساب و شاهد معتبر انتساب طرف در همان پرونده می‌خواهد. | K-02/07/09 · Phase 04/06/09 حسب شاهد |
| [E25](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | Representation | CASE · T,S | RepresentationId در OwnerTenantId، پرونده، شخص و دامنه عمل. یک شخص یا یک پرونده ۰..* نمایندگی مستقل دارد. | واسط | 1/1/1 | ثبت/بررسی، تأیید، تغییر مستدل، انقضا یا لغو. حق فقط برای نماینده، شخص، پرونده، عمل و بازه معتبر است. | K-02/07/09 · Phase 04/06/09 حسب شاهد |

### CASE، DOC و ASM

| منبع | قلم | مالک و دامنه | کلید منطقی و والد/نسخه | نوع | سهم | علت تفکیک یا نگاشت | قید و مقصد |
| --- | --- | --- | --- | --- | --- | --- | --- |
| [26:172](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | CaseRecord | CASE · T / S حسب تحویل | X01 | پایه | 1/1/1 | صف، وضعیت، منشأ و Tenant ثابت. Draft و Open در همان هویت ثبت در مدل اولیه. قدرت مشاهده/تغییر مرحله‌ای و شاهد ثبت جداست. | K23-02/03/04/09 · D01 · Phase 04/06/09 حسب شاهد |
| [26:173](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | AccidentFact | CASE · T / S حسب تحویل | X01؛ مؤلفه CaseRecord | مؤلفه | 1/0/0 | مؤلفه نوع‌دار والد پس از D01. هویت و تاریخچه از X01 و CaseHistory. | K23-02/04/08 · D01 · Phase 04/06/09 حسب شاهد |
| [26:174](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | Participant | CASE · T / S حسب تحویل | X01 + ParticipantId؛ X02 | پایه | 1/1/1 | چند شخص یا طرف با منشأ و انتساب اختیاری IAM. لغو یا اصلاح انتساب با تاریخچه و دسترسی شخصی مستقل. ادغام با خودرو/حساب نامعتبر است. | K23-01/02/03 · Phase 04/06/09 حسب شاهد |
| [26:175](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | CaseVehicle | CASE · T / S حسب تحویل | X01 + VehicleId؛ واقعیت همان والد | پایه | 1/1/1 | چند خودرو مستقل، مدل الزامی حسب نوع و سقف تراکنشی V1. نگهداری و تصحیح منشأ مستقل از طرف و بیمه‌نامه. | K23-01/02 · Phase 04/06/09 حسب شاهد |
| [26:176](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | ParticipantRole | CASE · T / S حسب تحویل | X01 + RoleLinkId؛ Participant و Vehicle شرطی | واسط | 1/1/1 | نقش چندگانه، خودرو اختیاری، شاهد و تطابق دامنه. یک ستون نقش چند انتساب معتبر را از بین می‌برد. | K23-01/02 · Phase 04/06/09 حسب شاهد |
| [26:177](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | CoverageRecord | CASE · T / S حسب تحویل | X01 + CoverageId؛ نوع/طرف و خودرو حسب مورد | واسط | 1/1/1 | ترکیب دامنه طرف و پوشش دارای منشأ و نسخه. نگهداری سوابق و خواندن مرجع معتبر برای ارجاع. ستون ثابت چهارگانه یا یکی‌انگاری با درخواست خسارت مردود است. | K23-01/02/04 · Phase 04/06/09 حسب شاهد |
| [26:178](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | DuplicateDecision | CASE · T / S حسب تحویل | X01 + DecisionId؛ اصل همان Tenant | نسخه/تاریخچه | 1/1/1 | رابطه همان Tenant و جهت اصل با تاریخچه و دلیل. خواندن صف نیازمند نتیجه معتبر و کنترل تعارض است. حذف با اصلاح تصمیم مردود است. | K23-01/02/04 · Phase 04/06/09 حسب شاهد |
| [26:179](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | CaseHistory | CASE · T / S حسب تحویل | X01 + ChangeId؛ قبل/بعد | نسخه/تاریخچه | 1/1/1 | سابقه CASE و شاهد میدان تغییر/تصمیم و اثر. نسخه متعلق به والد و قبل/بعد حفظ می‌شوند. ادغام با AUD صلاحیت و چرخه حذف را مخلوط می‌کند. | K23-04/06/08 · Phase 04/06/09 حسب شاهد |
| [26:180](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | InsurerHandoff | CASE · T / S حسب تحویل | X01 + HandoffId؛ X03 | پایه | 1/1/1 | فقط مسیر بیمه‌گر، کارگزاری مقصد و ثبت‌کننده ثابت، صف و پایان اختیار مستقل. نگهداشت در Case تنها در صورت اثبات جداسازی و چرخه برابر قابل ارزیابی است. | K23-01/03/04 · Phase 04/06/09 حسب شاهد |
| [26:181](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | HandoffRevision | CASE · T / S حسب تحویل | HandoffId + VersionId؛ X01 | نسخه/تاریخچه | 1/1/1 | هر نتیجه/گذار X03، علت و Actor. مرجع نسخه دقیق و سابقه دید رسید. ادغام با CaseHistory در صورت قید نوع، همسانی نگهداری و حق قابل مقایسه است. | K23-04/08 · Phase 04/06/09 حسب شاهد |
| [26:182](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | Document | DOC · T / S حسب مرجع | X01 + DocumentId | پایه | 1/1/1 | Metadata و دسته با رؤیت کنترلی، هویت پایدار و امکان چند نسخه. نگهداری در FileObject موجب تکرار فراداده و افشای محل ذخیره می‌شود. | K23-01/03 · Phase 04/06/09 حسب شاهد |
| [26:183](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | DocumentVersion | DOC · T / S حسب مرجع | DocumentId + VersionId؛ X01/FileId | نسخه/تاریخچه | 1/1/1 | بایت ثابت و منشأ، جایگزینی اتمیک و نسخه مرجع بررسی. الحاق به والد به‌شکل overwrite تاریخچه را از دست می‌دهد. | K23-01/04/07 · Phase 04/06/09 حسب شاهد |
| [26:184](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | FileObject | DOC · T / S حسب مرجع | X01 + FileId؛ رزرو تا نسخه ثابت | فنی | 1/1/1 | رزرو و تطبیق پیش از نسخه، کنترل اسکن و جریان بایت، Hold و پاکسازی. وضعیت فنی مستقل از چرخه بررسی و شمار نسخ. | K23-03/07/08 · Phase 04/06/09 حسب شاهد |
| [26:185](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | DocumentAttachment | DOC · T / S حسب مرجع | X01 + AttachmentId؛ DocumentVersion و هدف نوع‌دار | واسط | 1/1/1 | مرجع‌های نسخه‌دار متعدد با مخاطب/هدف و منشأ مستقل. قید گونه و تطابق قرارداد ضروری است. | K23-01/03/07 · Phase 04/06/09 حسب شاهد |
| [26:186](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | DocumentRequest | DOC · T / S حسب مرجع | X01 + RequestId | پایه | 1/1/1 | منبع، ثبت‌کننده، چرخه کلی و مراجعه چند قلم. تصمیم لغو و بازگشایی مستقل از تکمیل زوج. | K23-01/04/09 · ADR-134 · Phase 04/06/09 حسب شاهد |
| [26:187](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | RequestItem | DOC · T / S حسب مرجع | RequestId + ItemId؛ X01 | پایه | 1/1/1 | نوع، وصف و الزام قابل تعیین در درخواست و چند مخاطب. تکرار وصف در هر زوج زائد است. | K23-01/09 · Phase 04/06/09 حسب شاهد |
| [26:188](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | RequestRecipient | DOC · T / S حسب مرجع | RequestId + RecipientId؛ X01 | واسط | 1/1/1 | مخاطب درخواست با هویت مستقل و مرجع معتبر. حذف جدول فقط در صورت امکان نگهداری همان هویت و عضویت در درخواست در سطح زوج قابل بررسی است. | K23-01/03 · Phase 04/06/09 حسب شاهد |
| [26:189](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | ItemRecipient | DOC · T / S حسب مرجع | RequestId + ItemRecipientId؛ (ItemId, RecipientId) هم‌والد | واسط | 1/1/1 | کلید نامزد زوج قلم و مخاطب، چرخه و تصمیم مستقل. تخت‌سازی در Request باعث تداخل پاسخ‌ها می‌شود. | K23-01/04/09 · Phase 04/06/09 حسب شاهد |
| [26:190](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | ResponseVersion | DOC · T / S حسب مرجع | ItemRecipientId + ResponseVersionId؛ X01/Request | نسخه/تاریخچه | 1/1/1 | اطلاعات یا فایل دقیق همان زوج، حفظ منشأ و نتیجه نسخه پیشین. جدایی از FileObject به‌دلیل پاسخ اطلاعاتی. | K23-01/04 · Phase 04/06/09 حسب شاهد |
| [26:191](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | ItemHistory | DOC · T / S حسب مرجع | ItemRecipientId + ChangeId؛ پاسخ هم‌زوج در بررسی | نسخه/تاریخچه | 1/1/1 | گذار، نتیجه، شاهد و نسخه خاص پاسخ. جایگزینی پاسخ تاریخچه تصمیم را جابه‌جا نمی‌کند. | K23-01/04 · D02 · Phase 04/06/09 حسب شاهد |
| [26:192](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | RequestHistory | DOC · T / S حسب مرجع | RequestId + ChangeId؛ مجموعه زوج‌های هم‌درخواست | نسخه/تاریخچه | 1/1/1 | تصمیم جمعی، لغو یا بازگشایی همراه علت و نگهداری. ادغام دو تاریخچه فقط با والد نوع‌دار و قید و نگهداری یکسان قابل ارزیابی. | K23-01/04 · D02 · Phase 04/06/09 حسب شاهد |
| [26:193](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | AssessmentRound | ASM · T / S حسب مرجع | X01 + RoundId | پایه | 1/1/1 | وضعیت فعال، قید پرونده، علت و ارجاع نوبت مجدد. مسئولیت و نگهداری عرضه و تخصیص از آن جداست. | K23-05/09 · D03 · Phase 04/06/09 حسب شاهد |
| [26:194](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | AssessmentScopeItem | ASM · T / S حسب مرجع | RoundId + ScopeItemId؛ هدف نوع‌دار هم‌پرونده | واسط | 1/1/1 | هدف‌های نوع‌دار چندگانه، شخص یا قلم معتبر و منشأ نوبت مجدد. قید دامنه مانع پیوند به هدف پرونده دیگر می‌شود. | K23-01 · Phase 04/06/09 حسب شاهد |
| [26:195](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | AssessmentOffer | ASM · T / S حسب مرجع | RoundId + OfferId؛ X01 | پایه | 1/1/1 | مهلت و Snapshot مستقل، یک نتیجه معتبر، چند نشر تاریخی. با تخصیص یکی نمی‌شود چون انقضا و لغو بدون برنده معتبرند. | K23-03/05 · Phase 04/06/09 حسب شاهد |
| [26:196](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | AssessmentAssignment | ASM · T / S حسب مرجع | RoundId + AssignmentId؛ OfferId اختیاری | پایه | 1/1/1 | عامل و عضویت معتبر، شروع، پایان و حق زمان‌دار مستقل. در مسیر مستقیم یا اصلاح ممکن است OfferId وجود نداشته باشد. | K23-03/05 · Phase 04/06/09 حسب شاهد |
| [26:197](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | AssessmentReport | ASM · T / S حسب مرجع | RoundId + ReportId؛ X01؛ Pointer هم‌والد | پایه | 1/1/0 | ظرف ۰..۱ پیشنهادی گزارش، نسخه‌های متعدد و خواندن تأیید جاری. ادغام با Round مشروط به احراز هویت و چرخه مشترک و تأیید قرارداد است. | K23-01/04/05 · D03 · Phase 04/06/09 حسب شاهد |
| [26:198](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | ReportVersion | ASM · T / S حسب مرجع | X01 + RoundId + ReportId + VersionId؛ Assignment هم‌نوبت | نسخه/تاریخچه | 1/1/1 | پیش‌نویس و نسخه تثبیت‌شده طبق گذار، منشأ، عامل و پیوست. نسخه نهایی و مرجع CLM باید پایدار باشند. | K23-01/03/04/05 · Phase 04/06/09 حسب شاهد |
| [26:199](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) | AssessmentHistory | ASM · T / S حسب مرجع | RoundId + ChangeId؛ هدف نوع‌دار/نسخه | نسخه/تاریخچه | 1/1/1 | شاهد گذارهای نوبت، عرضه، تخصیص و بررسی نسخه. مرجع‌های نوع‌دار با والد و رابطه معتبر. جدایی بیشتر اگر حق دسترسی یا Retention ناسازگار باشد. | K23-04/05/08 · Phase 04/06/09 حسب شاهد |

### CLM، مشترک و عملیات

| منبع | قلم | مالک و دامنه | کلید منطقی و والد/نسخه | نوع | سهم | علت تفکیک یا نگاشت | قید و مقصد |
| --- | --- | --- | --- | --- | --- | --- | --- |
| [L24-01](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | ClaimRequest | CLM · T/S | X01 + RequestId؛ مقصد تثبیت‌شده | پایه | 1/1/1 | مقصد تثبیت‌شده و پیوند اصل در مالک. رابطه جایگزین مستقل فعلاً هویت جدا نمی‌خواهد. چند شاخه یا تاریخ مستقل تابع شاهد، K24-01/02. | K24-01/02 · Phase 04/06/09 حسب شاهد |
| [L24-02](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | ClaimVersion | CLM · T/S | RequestId + ClaimVersionId؛ X04 و Ordinal | نسخه/تاریخچه | 1/1/1 | Snapshot ارجاع در نسخه ثابت همان درخواست. نسخه از Head جدا برای چندگانگی و ارجاع دقیق. ADR-131، K24-02. | K24-02 · Phase 04/06/09 حسب شاهد |
| [L24-03](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | ClaimVersionItem | CLM · T/S | ClaimVersion + VersionItemId؛ منشأ قلم ثابت | واسط | 1/1/1 | منشأ قلم در رابطه نسخه با قلم مالک، فهرست بدون قید FK و چندگانگی کافی نیست. K24-01/03. | K24-01/03 · Phase 04/06/09 حسب شاهد |
| [L24-04](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | ClaimVersionDocument | CLM · T/S | ClaimVersion + BindingId؛ نسخه DOC | واسط | 1/1/1 | مصرف DOC و نگهداری نسبت نسخه با مدرک و در صورت نیاز قلم همان نسخه. رابطه قلم و فایل دانه‌بندی متفاوت دارند. K24-01. | K24-01 · Phase 04/06/09 حسب شاهد |
| [L24-05](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | ClaimTransition | CLM · T/S | RequestId + TransitionId؛ نسخه هدف شرطی | نسخه/تاریخچه | 1/1/1 | سابقه نوع‌دار در چرخه درخواست. ستون وضعیت جاری اثر Actor و زمان‌های متعدد را حفظ نمی‌کند. یک گروه تاریخ برای گذارها، K24-02/05. | K24-02/05 · Phase 04/06/09 حسب شاهد |
| [L24-06](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | ReviewResponse | CLM · T/S | RequestId + ResponseId؛ گذار یکتای بررسی همان نسخه | نسخه/تاریخچه | 1/1/1 | امکان ستون‌های نوع‌دار در گذار دارای subtype با قید مالک/هدف و مرجع مستقل از پاسخ برای اعتراض/مبلغ در TASK-025 بررسی شود. پیوند فقط به گذار بررسی و همان نسخه، K24-02. | K24-02 · Phase 04/06/09 حسب شاهد |
| [L24-07](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | ApprovedAmountVersion | CLM · T/S | RequestId + ApprovedAmountVersionId؛ پاسخ Accepted | نسخه/تاریخچه | 1/1/1 | هویت تصمیم از Parent/Version، بدون Header اضافی. نگهداری در پاسخ سابقه تصویب مجدد را مخدوش می‌کند، K24-03. | K24-03 · Phase 04/06/09 حسب شاهد |
| [L24-08](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | ApprovedShare | CLM · T/S | ApprovedAmountVersion + ApprovedShareId؛ قلم و X02 | واسط | 1/1/1 | اجزا با قلم و گیرنده نوع‌دار. جداسازی برای چند سهم و FK قابل ارجاع؛ کل و جزء دوباره‌شماری نمی‌شوند، K24-03. | K24-03 · Phase 04/06/09 حسب شاهد |
| [L24-09](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | PaymentRecord | CLM · T/O/S | RequestId + PaymentId؛ گیرنده اصلی X02 و ثبت‌کننده ثابت | پایه | 1/1/1 | یک درخواست، یک گیرنده اصلی X02، هویت و سازمان ثبت‌کننده ثابت. مالک و پرداخت‌کننده جدا. مؤلفه افزایشی تطبیق نسخه‌دار ADR-169 در همین رکورد، با سهم +۰ در شمار منطقی. | K24-01/02/04/05/07 · Phase 04/06/09 حسب شاهد |
| [L24-10](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | PaymentVersion | CLM · T/O/S | PaymentId + PaymentVersionId؛ مرجع تصویب و گیرنده ثابت اثر | نسخه/تاریخچه | 1/1/1 | اصلاح و Void در یک خانواده تاریخ، جدول مستقل به‌ازای عمل لازم نیست. نسخه جاری هم‌والد، K24-02/03. | K24-02/03 · Phase 04/06/09 حسب شاهد |
| [L24-11](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | Discrepancy | CLM · T/O/S | RequestId + DiscrepancyId؛ پرداخت هم‌والد شرطی | پایه | 1/1/1 | هدف درخواست و در صورت وجود پرداختِ همان درخواست. هم‌مکانی در پرداخت مغایرت مستقل از تغییر یا ایجاد پرداخت را پنهان می‌کند، K24-03/05. | K24-03/05 · Phase 04/06/09 حسب شاهد |
| [L24-12](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | DiscrepancyVersion | CLM · T/O/S | DiscrepancyId + DiscrepancyVersionId؛ اثر و بررسی مالی | نسخه/تاریخچه | 1/1/1 | تاریخ گزارش و رفع همراه اختیار مستقل. هم‌مکانی در Head فقط با حفظ شواهد چندگانه و نگهداری قابل سنجش است، K24-05. | K24-05 · Phase 04/06/09 حسب شاهد |
| [L24-13](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | Objection | CLM · T/S | RequestId + ObjectionId؛ پاسخ ثابت | پایه | 1/1/1 | مرجع ثابت پاسخ و درخواست. همراه پاسخ، چرخه و حق مستقل اعتراض قابل اعمال نیست، K24-01/05. | K24-01/05 · Phase 04/06/09 حسب شاهد |
| [L24-14](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | ObjectionVersion | CLM · T/S | ObjectionId + ObjectionVersionId؛ تصمیم نسخه‌دار | نسخه/تاریخچه | 1/1/1 | تاریخ وضعیت/Actor/شاهد در یک خانواده نوع‌دار. ادغام با رخداد مغایرت به‌علت هدف ثابت و اختیار متمایز به قید تازه نیاز دارد، K24-05. | K24-05 · Phase 04/06/09 حسب شاهد |
| [L24-15](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | AllocationA | CLM · T/O/S | ApprovedShareRef تاریخی در PaymentVersion | مقایسه تاریخی | 0/0/0 | یک سهم برای هر اثر Valid در بدیل سابق. حفظ هویت پرداخت چندقلمی در A ممکن نیست، K24-03. | K24-03 · Phase 04/06/09 حسب شاهد |
| [L24-16](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | PaymentAllocation | CLM · T/O/S | PaymentVersion + PaymentAllocationId؛ ApprovedShare ثابت هم‌دامنه | واسط | 1/1/1 | پیوند نسخه ثابت به سهم همان دامنه، جمع اتمیک، تاریخچه و Restore. حق از مالکان موجود می‌آید. این تنها واسط اضافه نسبت به A است، K24-01/03/07. | K24-01/03/07 · Phase 04/06/09 حسب شاهد |
| [L24-17](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | CfgTarget | CFG · T/G | TargetRef؛ Draft در همان مالک | پایه | 1/1/1 | پیش‌نویس در مالک و دارایی با مرجع نسخه. نامزد یک رکورد کار برای یک هدف، شکل تاریخ و ایجاد Draft مستقل تابع شاهد نیاز، K24-06. | K24-06 · Phase 04/06/09 حسب شاهد |
| [L24-18](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | CfgSnapshot | CFG · T/G | TargetRef + SnapshotId؛ Snapshot کامل | نسخه/تاریخچه | 1/1/1 | Snapshot کامل نوع‌دار و مرجع فعال. بدیل سرآیند با یک گروه جزء نوع‌دار اضافه در صورتی که مرز یکجا و قید دارایی حفظ شود، +۱ مشروط فقط برای آن بدیل. K24-06. | K24-06 · Phase 04/06/09 حسب شاهد |
| [L24-19](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | FeatureFlag | CFG · T/G | ScopeRef + FlagKey؛ حق تغییر مستقل | پایه | 1/1/1 | هم‌مکانی در برند، اختیار پلتفرم و چرخه فعال‌سازی مستقل را مخدوش می‌کند. کد ثابت عملیات در مالک، K24-06. | K24-06 · Phase 04/06/09 حسب شاهد |
| [L24-20](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | FeatureFlagVersion | CFG · T/G | ScopeRef + FlagKey + FlagVersionId | نسخه/تاریخچه | 1/1/1 | استفاده از Audit به جای سابقه انتشار هم‌ارز نیست. تاریخ نوع‌دار بر Target/Key، K24-06. | K24-06 · Phase 04/06/09 حسب شاهد |
| [L24-21](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | Notification | NTF · T/S | NotificationId؛ رخداد/گیرنده/نسخه | پایه | 1/1/1 | می‌تواند شاهد مصرف داخلی هم‌چرخه را حمل کند. مخاطب، ایجاد و دیده‌شدن مستقل از کوشش کانال‌اند، K24-06. | K24-06 · Phase 04/06/09 حسب شاهد |
| [L24-22](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | DeliveryAttempt | NTF · T/S | NotificationId + DeliveryAttemptId؛ کانال/تلاش | فنی | 1/1/1 | در حالت چند کوشش/کانال، فرستادن نامعلوم و Retry با مرجع مستقل. ستون آخرین کوشش سابقه را حذف می‌کند، K24-06. | K24-06 · Phase 04/06/09 حسب شاهد |
| [L24-23](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | AuditEnvelope | AUD · G/O/T | AuditEventId + AttemptRef؛ دامنه واقعی یا نامعلوم | فنی | 1/1/1 | کلاس‌های محدود A/B/C در یک پاکت و Contract مرجع نوع‌دار. جدول به ازای کلاس لازم نیست. Origin و scope نتیجه و شاهد جدا، K24-05. | K24-05 · Phase 04/06/09 حسب شاهد |
| [L24-24](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | TechnicalReceipt | میزبان اثر · دامنه اثر | `ScopedKey`، کلید یکتا در دامنه معتبر IP؛ مرجع نتیجه | فنی | 1/1/1 | دوام هم‌Commit با اثر، حق بازیابی و تطبیق محتوا با `Fingerprint` روی همان رسید. تغییر `Fingerprint` یکتایی `ScopedKey` را تغییر نمی‌دهد. K24-04 و I24-06. | K24-04 · Phase 04/06/09 حسب شاهد |
| [L24-25](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | OutboxEvent | میزبان اثر · دامنه اثر | EventId + Stream/Version؛ قصد نوع‌دار | فنی | 1/1/1 | قصد قابل استخراج از رخداد و چرخه هم-Commit در یک نامزد مشترک. ارسال یا دریافت خارجی رکورد اختصاصی مالک خود را دارد، K24-05/06. | K24-05/06 · Phase 04/06/09 حسب شاهد |
| [L24-26](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | ConsumptionWitness | مصرف‌کننده · دامنه اثر | ConsumerRef + EventAndVersionRef؛ در اثر هم‌چرخه | مؤلفه | 0/0/0 | یکتایی مصرف‌کننده/رخداد/نسخه و Commit مشترک. اگر رخداد بدون نتیجه ماندگار، چند اثر، آزادی پاک‌سازی یا بازسازی وجود دارد و ضبط شاهد در اثر قابل اثبات نیست، گزینه جدا بررسی شود. K24-06. | K24-06 · Phase 04/06/09 حسب شاهد |
| [L24-27](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | ExportJob | RPT · T/O/G/S | ExportJobId؛ دامنه و برش و نسخه خروجی | فنی | 1/1/1 | مرجع بایت و شاهد تولید در مالک کار تا وقتی یک خروجی معتبر هم‌چرخه شاهد دارد. نسخه‌های مستقل نتیجه به تصمیم و شاهد نیاز دارند. K24-05/06. | K24-05/06 · Phase 04/06/09 حسب شاهد |
| [L24-28](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | ReportingProjection / FinanceRead | RPT و مالکان · T/O/G/S | Watermark و نسخه‌های مالک؛ CLM برای مبلغ قطعی | نما/مشتق | 0/0/0 | سازوکار ذخیره/بازسازی Projection پس از شاهد خواندن و نگهداری. RPT رقم قطعی را از CLM می‌خواند. | K24-05/06 · AP-10 · Phase 04/06/09 حسب شاهد |
| [L24-29](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | RestoreManifest | عملیات · دامنه مصوب | RestoreRunId؛ برش ایزوله | فنی | 1/1/1 | شاهد یک اجرای مستقل و وضعیت تطبیق. با Audit یا Backup ادغام نمی‌شود زیرا دروازه رفع توقف و چرخه دارد، K24-07. | K24-07 · Phase 04/06/09 حسب شاهد |
| [L24-30](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | RestoreWitness | عملیات و مالک شاهد · دامنه Restore | RestoreRunId + WitnessId؛ نوع/مالک/نسل | فنی | 1/1/1 | رابطه یکتا به اجرای Restore، نوع شاهد، scope و نسل مالک. بدیل بسته نوع‌دار ثابت اگر آدرس‌دهی همه شواهد، چندگانگی و بررسی مستقل مقاوم باشند. K24-07. | K24-07 · Phase 04/06/09 حسب شاهد |
| [L24-31](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | OwnerPolicyEvidence | مالکان · دامنه مالک | FieldPolicyVersionRef و H01–H03 | مؤلفه | 0/0/0 | نسخه فرهنگ به مخزن مصون و قابل حل یا نگاشت رابطه‌ای مشروط، محل باز. نه EAV و نه تکثیر سند حساس. | ADR-135 · Phase 04/06/09 حسب شاهد |
| [L24-32](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | ClosureWitness / Guard | CASE و CLM · T | X01 و نسل CASE/CLM و نسل موانع | قرارداد | 0/0/0 | هویت مستقل Guard لازم احراز نشده. صورت منطقی در مالک، K24-05. | K24-05 · Phase 04/06/09 حسب شاهد |
| [L24-33](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | TypedReferences | IAM/ORG/CASE/DOC/ASM و CLM · دامنه مالک | E24/E25، X01–X04 و DOC/ASM | بازاستفاده | 0/0/0 | مصرف مالک و کد ثابت. گزینه‌های پیکربندی‌پذیر تحت نسخه و اختیار CFG می‌مانند. | K24-01 · Phase 04/06/09 حسب شاهد |
| [L24-34](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | OperationAndCut | میزبان و Feature · دامنه اثر | Operation/Attempt/Watermark، AP-05 | قرارداد | 0/0/0 | شناسه/قرارداد برای پیوند. شاهد عمل به‌تناسب در رسید، Audit و مالک باقی می‌ماند. | K24-05 · AP-05 · Phase 04/06/09 حسب شاهد |
| [L24-35](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) | OutboxIntent | میزبان اثر · دامنه اثر | DestinationContractRef + EventVersionRef؛ جزء OutboxEvent | مؤلفه | 0/0/0 | در صورت اثبات چرخه مستقل و ناکافی‌بودن نوع محدود، یک رابطه فرزند به‌ازای نوع مقصد قابل ارزیابی است. انتخاب و شمار آن بیرون برآورد مقایسه پایه است. K24-06. | K24-06 · Phase 04/06/09 حسب شاهد |

### قراردادها و مؤلفه‌های مشترک

| منبع | قلم | مالک و دامنه | کلید منطقی و والد/نسخه | نوع | سهم | علت تفکیک یا نگاشت | قید و مقصد |
| --- | --- | --- | --- | --- | --- | --- | --- |
| [X01](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | CASE_REF | CASE · T | زوج Tenant مالک و CaseId. مالک ثابت از ثبت نهایی. واگذار به TASK-023. | قرارداد | 0/0/0 | قرارداد Resolve مالک. تعریف فیلد در فرهنگ. | K-01/02/04 · K23-01 · K24-01 · Phase 04/06/09 حسب شاهد |
| [X02](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | PARTICIPANT_REF | CASE · T | CaseId، Tenant مالک و ParticipantId و گونه انتساب. مرجع شخص در صورت احراز. طرف پیش از حساب ممکن است ثبت شود. واگذار به TASK-023. | قرارداد | 0/0/0 | قرارداد Resolve مالک. تعریف فیلد در فرهنگ. | K-01/02/04 · K23-01 · K24-01 · Phase 04/06/09 حسب شاهد |
| [X03](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | HANDOFF_REF | CASE · T,S | مرجع تحویل معتبر همان پرونده، سازمان ثبت‌کننده و مقصد و مرحله. واگذار به TASK-023. | قرارداد | 0/0/0 | قرارداد Resolve مالک. تعریف فیلد در فرهنگ. | K-01/02/04 · K23-01 · K24-01 · Phase 04/06/09 حسب شاهد |
| [X04](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) | REFERRAL_REF | CLM · T,S | مرجع نسخه ثابت ارجاع، پرونده، Tenant مالک و بیمه‌گر مقصد. واگذار به TASK-024. | قرارداد | 0/0/0 | قرارداد Resolve مالک. تعریف فیلد در فرهنگ. | K-01/02/04 · K23-01 · K24-01 · Phase 04/06/09 حسب شاهد |
| [H01](tasks/TASK-022-DATA_DICTIONARY.md) | EvidenceRef و VersionedChange | مالک اثر/AUD · مالک مفهوم و AUD در دامنه اثر | مرجع نوع‌دار و نسخه طبق فرهنگ | مؤلفه | 0/0/0 | مؤلفه در شاهد مالک و AUD حسب اثر. | K-08 · K24-05/07 · ADR-135 · Phase 04/06/09 حسب شاهد |
| [H02](tasks/TASK-022-DATA_DICTIONARY.md) | ActorEvidence | مالک اثر/AUD · مالک اثر و AUD در دامنه جاری | مرجع نوع‌دار و نسخه طبق فرهنگ | مؤلفه | 0/0/0 | مؤلفه در شاهد مالک و AUD حسب اثر. | K-08 · K24-05/07 · ADR-135 · Phase 04/06/09 حسب شاهد |
| [H03](tasks/TASK-022-DATA_DICTIONARY.md) | LegalBasisAndRetentionRef | مالک اثر/AUD · مالک داده و سیاست حقوقی | مرجع نوع‌دار و نسخه طبق فرهنگ | مؤلفه | 0/0/0 | مؤلفه در شاهد مالک و AUD حسب اثر. | K-08 · K24-05/07 · ADR-135 · Phase 04/06/09 حسب شاهد |

نماهای صف و اصل CASE، سرنخ تشابه، وضعیت مشتق DOC، نمای کمینه عرضه، فرم‌های REST و Resolve در Feature، و ارجاع‌های نسخه در سایر ماژول‌ها حقایق مالک را بازنمایی می‌کنند. L24-28 خانواده نمای مشتق RPT و قرارداد FinanceRead است. E24/E25 در مدل ۲۶ و X/H در مدل‌های بعدی بازاستفاده‌اند. H01–H03 سیاست و شاهد را در مالک و AUD پیوند می‌دهند. L24-15 مقایسه تاریخی A است.

### نگاشت مفاهیم

| شناسه و مفهوم | مقصد یکتا یا چند قلم مستقل و علت |
| --- | --- |
| [C01](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Account | E01/E03 و E07–E09 برای حساب، شاهد پیوند و احراز. |
| [C02](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Person Identity | E02/E03 و مصرف اختیاری PersonId در X02. |
| [C03](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Phone Credential | E04/E06 برای Binding و مصرف موقت. E05 عامل مستقل کارکنان. |
| [C04](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Organization و Brokerage Tenant | E12/E13، تفکیک سازمان از شناسهٔ دامنه. |
| [C05](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Membership | E14/E18، هویت عضویت و چند اعطای مستقل. |
| [C06](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Organization Relationship | E20/E21/E22، رابطه، دو شاهد نسخه‌دار و حق ادامهٔ کار. |
| [C07](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Role and Permission | C07a در ORG با E15–E19. C07b در IAM با E10/E11. یک ردیف مرجع با دو مالک دامنه. |
| [C08](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Authorized Representation | E25 با X01/X02. |
| [C09](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Case | `26:172/178/179` و L24-32، ثبت و تصمیم/تاریخچه/Guard. |
| [C10](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Case Participant | `26:174/176` و X02 برای طرف و نقش. |
| [C11](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Account–Case Relationship | E24 با E01، X01 و X02. |
| [C12](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Accident، Vehicle و جایگاه بیمه‌نامه | `26:173` در مؤلفهٔ `26:172` پس از D01، و `26:175/177` برای خودرو و پوشش. `26:176/179` نسبت و تاریخچه را تکمیل می‌کنند. |
| [C13](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Document و Document Version | `26:182–185` برای ظرف، نسخه، بایت و پیوند. |
| [C14](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Document Request، Item و Recipient | `26:186–192` برای درخواست، قلم، مخاطب، زوج و شواهد هر دو سطح. |
| [C15](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Assessment Offer | `26:193/195/199` برای نوبت، چرخهٔ نشر و سابقه. |
| [C16](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Assessment Assignment | `26:193/194/196/199` برای تعیین دامنه و چرخهٔ حق. |
| [C17](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Assessment Report و Report Version | `26:197/198/199` با Round و مراجع نسخهٔ پیوست. |
| [C18](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Claim Request و Request Version | L24-01–05 و X04 برای ظرف، Snapshot و گذار. |
| [C19](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Insurer Response | L24-06 به L24-05 و همان مقصد/نسخه. |
| [C20](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Approved Compensation و نسخهٔ مبلغ | L24-07/08 از پاسخ پذیرفته‌شده، سهم قلم و X02. |
| [C21](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Payment Record و Correction/Void History | L24-09/10/16 و L24-24 برای اثر و شاهد تکرار. |
| [C22](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Financial Discrepancy | L24-11/12 با مرجع اختیاری Payment و تصمیم مستقل. |
| [C23](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Objection | L24-13/14 با L24-06 برای پاسخ ثابت. |
| [C24](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Insurer Handoff | `26:180/181` و X03. |
| [C25](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Branding Configuration و Feature Flags | L24-17/18 نشر و L24-19/20 اختیار مستقل Flag. |
| [C26](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Subscription Records | E23 در E12 با سابقهٔ دوره. |
| [C27](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Notification | L24-21/22 و رخداد L24-25 برای اعلان و کوشش. |
| [C28](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Audit Event | L24-23، H02/H03 و هم‌بستگی L24-34. |
| [C29](24-DATABASE_CONCEPTUAL_MODEL.md#موجودی-مرجع-و-انتساب) · Reporting Projections | L24-28 برای خواندن و L24-27 برای کار خروجی. |

C07 یک مفهوم با دو قلمرو C07a و C07b است. سهم شمار همه ردیف‌های C صفر است زیرا نامزدهای آن‌ها در موجودی بالا مشخص‌اند.

## بازتولید شمار و حدود ادغام

| مالک | پایه | واسط | نسخه/تاریخچه | فنی | قبل D01 | جاری | با احراز هر دو |
| --- | --- | --- | --- | --- | --- | --- | --- |
| IAM | 5 | 2 | 1 | 3 | 11 | 11 | 11 |
| ORG | 4 | 6 | 2 | 0 | 12 | 12 | 11 |
| CASE | 4 | 4 | 3 | 0 | 12 | 11 | 11 |
| DOC | 3 | 3 | 4 | 1 | 11 | 11 | 11 |
| ASM | 4 | 1 | 2 | 0 | 7 | 7 | 6 |
| CLM | 4 | 4 | 7 | 0 | 15 | 15 | 15 |
| CFG | 2 | 0 | 2 | 0 | 4 | 4 | 4 |
| NTF | 1 | 0 | 0 | 1 | 2 | 2 | 2 |
| AUD | 0 | 0 | 0 | 1 | 1 | 1 | 1 |
| RPT | 0 | 0 | 0 | 1 | 1 | 1 | 1 |
| میزبان اثر/عملیات | 0 | 0 | 0 | 4 | 4 | 4 | 4 |
| جمع | 27 | 20 | 21 | 11 | 80 | 79 | 77 |

| سناریو | محاسبه و شکل | کاهش از ۸۰ |
| --- | --- | --- |
| ورودی محافظه‌کار | ۲۵ E + ۲۸ مدل ۲۶ + ۲۷ L24 = ۸۰ | ۰٪ |
| مبنای جاری | ۸۰ − یک پایه AccidentFact = ۷۹؛ D01 اعمال شد | ۱٫۲۵٪ |
| احراز تنها یکی از D03/D07 | ۷۹ − یک پایه = ۷۸؛ بدون جبران | ۲٫۵٪ |
| احراز هر دو D03 و D07 | ۷۹ − E13 − AssessmentReport = ۷۷؛ ۲۵ پایه، ORG 11 و ASM 6، بدون جبران | ۳٫۷۵٪ |

Inbox، گروه جزء CFG و قصد مستقل Outbox هرکدام فقط با شاهد ضرورت و رأی جدا بالقوه +۱ هستند. D08 فقط به ازای هر قلم منتقل‌شده به Store هم‌ارز بالقوه −۱ دارد و تعهد ماندگاری پابرجاست. میزبان اثر و عملیات چهار قلم فنی دارد. مالکیت ده ماژول مصوب ثابت است. D09-CASE1/CASE2، D09-DOC1/D02، D09-CLM1 و سایر فرصت‌های Stage A2 معوق‌اند. مبنای مقایسه کمینه موجه ADR-120/142 است. [وارسی Stage A2](tasks/TASK-025-CONSOLIDATION-REVIEW.md#d09--بررسی-فرصتهای-دیگر)

## راهنمای ERD و حدود یال‌ها

هر گره با نام موجودی یک نامزد یا مؤلفه همان ردیف است. CaseRef، ParticipantRef، HandoffRef و ReferralRef نمای X01..X04 هستند. ReportVersionRef و DocumentVersionRef گواه نسخه مالکان ASM و DOC هستند. OperationRef، OperationAttempt و AuthoritativeCut قرارداد میزبان و Feature هستند. ConsumptionWitness، TenantComponent، ReportComponent و AccidentFact مؤلفه‌اند. ReportingProjection نمای مشتق است. دو خط عمودی یعنی یک، دایره همراه خط عمودی یعنی صفر یا یک و دایره همراه پنجه یعنی صفر تا چند. خط عمودی همراه پنجه یعنی یک تا چند. خط پیوسته تعلق و خط نقطه‌ای مرجع منطقی را نمایش می‌دهد. جدول هر نما از والد یا مرجع به مصرف‌کننده خوانده می‌شود. شروط گذار و دامنه علاوه بر چندگانگی برقرارند. متن Mermaid و جدول روابط از یک مجموعه ساخته شدند. Parser و render اجرا نشده‌اند.

### هویت و نشست

K-01/05/06/09. هر نشست زمینه واحد دارد. ارتباط عضویت یا Binding شرطی و Resolve از Feature است.

```mermaid
erDiagram
    Account ||..o{ AccountPersonLink : account
    Person ||..o{ AccountPersonLink : person
    Account ||..o{ PhoneCredential : binds
    Account ||..o{ StaffCredential : authenticates
    Account |o..o{ AuthenticationChallenge : targets
    PhoneCredential |o..o{ AuthenticationChallenge : uses_binding
    Account |o..o{ RecoveryRequest : resolves_target
    Account ||..o{ ReferenceSession : establishes
    ReferenceSession ||..o{ FreshAuthentication : qualifies
    Membership |o..o{ ReferenceSession : binds_context
```

| والد یا مرجع | چندگانگی | فرزند یا مصرف‌کننده | پیوند | شاهد منبع |
| --- | --- | --- | --- | --- |
| Account | `\|\|..o{` | AccountPersonLink | account | [66](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Person | `\|\|..o{` | AccountPersonLink | person | [67](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Account | `\|\|..o{` | PhoneCredential | binds | [68](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Account | `\|\|..o{` | StaffCredential | authenticates | [69](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Account | `\|o..o{` | AuthenticationChallenge | targets | [70](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| PhoneCredential | `\|o..o{` | AuthenticationChallenge | uses_binding | [71](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Account | `\|o..o{` | RecoveryRequest | resolves_target | [72](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Account | `\|\|..o{` | ReferenceSession | establishes | [73](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| ReferenceSession | `\|\|..o{` | FreshAuthentication | qualifies | [74](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Membership | `\|o..o{` | ReferenceSession | binds_context | [75](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |

### اختیار پلتفرم

K-06/08. شاهد حاکمیتی اعطا و عضویت سازمانی دو زنجیره مستقل‌اند.

```mermaid
erDiagram
    Account ||..o{ PlatformRoleGrant : holds
    Account ||..o{ PlatformAuthorityDecision : candidate
    PlatformAuthorityDecision ||..o{ PlatformRoleGrant : authorizes
    PlatformRoleGrant |o..o{ ReferenceSession : scopes_platform
```

| والد یا مرجع | چندگانگی | فرزند یا مصرف‌کننده | پیوند | شاهد منبع |
| --- | --- | --- | --- | --- |
| Account | `\|\|..o{` | PlatformRoleGrant | holds | [82](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Account | `\|\|..o{` | PlatformAuthorityDecision | candidate | [83](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| PlatformAuthorityDecision | `\|\|..o{` | PlatformRoleGrant | authorizes | [84](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| PlatformRoleGrant | `\|o..o{` | ReferenceSession | scopes_platform | [85](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |

### سازمان، عضویت و Tenant

K-02/03/04/09. دو یال OrganizationRelationship دو سمت نوع‌دار و دو شاهد همان نسخه‌اند.

```mermaid
erDiagram
    Organization ||..o| BrokerageTenant : defines_scope
    Account ||..o{ Membership : joins
    Organization ||..o{ Membership : admits
    Organization ||..o{ OrganizationRole : defines_role
    Organization ||..o{ Permission : defines_permission
    OrganizationRole ||..o{ RolePermission : has_permission
    Permission ||..o{ RolePermission : applies_to
    Membership ||..o{ MembershipRoleGrant : receives_role
    OrganizationRole ||..o{ MembershipRoleGrant : granted_role
    Membership ||..o{ Delegation : grantor
    Membership ||..o{ Delegation : grantee
    Permission ||..o{ Delegation : bounds_action
    Organization ||..o{ OrganizationRelationship : brokerage_side
    Organization ||..o{ OrganizationRelationship : insurer_side
    OrganizationRelationship ||..o{ RelationshipApproval : gathers
    Membership ||..o{ RelationshipApproval : approves
    OrganizationRelationship ||..o{ OngoingWorkGrant : limits_work
    Membership |o..o{ OngoingWorkGrant : limits_grantee
    Organization ||..o{ SubscriptionRecord : keeps_record
```

| والد یا مرجع | چندگانگی | فرزند یا مصرف‌کننده | پیوند | شاهد منبع |
| --- | --- | --- | --- | --- |
| Organization | `\|\|..o\|` | BrokerageTenant | defines_scope | [92](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Account | `\|\|..o{` | Membership | joins | [93](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Organization | `\|\|..o{` | Membership | admits | [94](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Organization | `\|\|..o{` | OrganizationRole | defines_role | [95](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Organization | `\|\|..o{` | Permission | defines_permission | [96](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| OrganizationRole | `\|\|..o{` | RolePermission | has_permission | [97](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Permission | `\|\|..o{` | RolePermission | applies_to | [98](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Membership | `\|\|..o{` | MembershipRoleGrant | receives_role | [99](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| OrganizationRole | `\|\|..o{` | MembershipRoleGrant | granted_role | [100](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Membership | `\|\|..o{` | Delegation | grantor | [101](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Membership | `\|\|..o{` | Delegation | grantee | [102](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Permission | `\|\|..o{` | Delegation | bounds_action | [103](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Organization | `\|\|..o{` | OrganizationRelationship | brokerage_side | [104](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Organization | `\|\|..o{` | OrganizationRelationship | insurer_side | [105](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| OrganizationRelationship | `\|\|..o{` | RelationshipApproval | gathers | [106](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Membership | `\|\|..o{` | RelationshipApproval | approves | [107](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| OrganizationRelationship | `\|\|..o{` | OngoingWorkGrant | limits_work | [108](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Membership | `\|o..o{` | OngoingWorkGrant | limits_grantee | [109](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Organization | `\|\|..o{` | SubscriptionRecord | keeps_record | [110](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |

### دسترسی شخصی و قراردادها

K-02/07. X01–X04 گره قراردادند. خروجی Resolve شاهد تعلق می‌دهد. E24/E25 حق را مستقل می‌سنجند.

در X03، `CaseRef` (X01) والد پرونده و `HandoffVersionRef` مرجع نسخه دقیق `HandoffRevision` در `InsurerHandoff` همان پرونده است. `DestinationBrokerageId` به سازمان کارگزاری (E12) سازگار با `OwnerTenantId` والد اشاره می‌کند. `RegisteringInsurerId` نقش جداگانه بیمه‌گر ثبت‌کننده است. [قرارداد X03 در فرهنگ](tasks/TASK-025-DATA_DICTIONARY.md#تعاریف-منبع-x01-تا-x04)

```mermaid
erDiagram
    BrokerageTenant ||..o{ CaseRef : owns_case
    CaseRef ||..o{ ParticipantRef : assigns
    Person |o..o{ ParticipantRef : identified_party
    CaseRef ||..o{ PersonalCaseGrant : scopes_personal
    ParticipantRef |o..o{ PersonalCaseGrant : identifies_subject
    Account |o..o{ PersonalCaseGrant : binds_account
    CaseRef ||..o{ Representation : scopes_representation
    ParticipantRef |o..o{ Representation : narrows_subject
    Person ||..o{ Representation : represented_party
    Account |o..o{ Representation : acts_as_representative
    CaseRef ||..o{ HandoffRef : belongs_handoff
    CaseRef ||..o{ ReferralRef : belongs_referral
    Organization ||..o{ HandoffRef : insurer_actor
    Organization ||..o{ HandoffRef : brokerage_destination
    Organization ||..o{ ReferralRef : insurer_destination
```

| والد یا مرجع | چندگانگی | فرزند یا مصرف‌کننده | پیوند | شاهد منبع |
| --- | --- | --- | --- | --- |
| BrokerageTenant | `\|\|..o{` | CaseRef | owns_case | [117](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| CaseRef | `\|\|..o{` | ParticipantRef | assigns | [118](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Person | `\|o..o{` | ParticipantRef | identified_party | [119](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| CaseRef | `\|\|..o{` | PersonalCaseGrant | scopes_personal | [120](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| ParticipantRef | `\|o..o{` | PersonalCaseGrant | identifies_subject | [121](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Account | `\|o..o{` | PersonalCaseGrant | binds_account | [122](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| CaseRef | `\|\|..o{` | Representation | scopes_representation | [123](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| ParticipantRef | `\|o..o{` | Representation | narrows_subject | [124](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Person | `\|\|..o{` | Representation | represented_party | [125](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Account | `\|o..o{` | Representation | acts_as_representative | [126](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| CaseRef | `\|\|..o{` | HandoffRef | belongs_handoff | [127](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| CaseRef | `\|\|..o{` | ReferralRef | belongs_referral | [128](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Organization | `\|\|..o{` | HandoffRef | insurer_actor | [129](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |
| Organization | `\|\|..o{` | HandoffRef | brokerage_destination | [`DestinationBrokerageId` در X03](tasks/TASK-025-DATA_DICTIONARY.md#تعاریف-منبع-x01-تا-x04) |
| Organization | `\|\|..o{` | ReferralRef | insurer_destination | [130](25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) |

### CASE

K23-01–05/09. مالک از ثبت نهایی ثابت است. حداکثر دو خودرو و دو انتساب رانندگی در دامنه مصوب. سقف دو خودرو برای Participant اعمال نمی‌شود.

```mermaid
erDiagram
    CaseRecord ||--o| AccidentFact : contains
    CaseRecord ||--o{ Participant : records
    AccidentFact ||--o{ CaseVehicle : involves
    Participant ||--o{ ParticipantRole : acts_as
    CaseVehicle o|--o{ ParticipantRole : relates_to
    CaseRecord ||--o{ CoverageRecord : records
    CaseVehicle o|--o{ CoverageRecord : relates_to
    Participant |o..o{ CoverageRecord : covered_participant
    CaseRecord ||--o{ CaseHistory : preserves
    CaseRecord ||--o{ DuplicateDecision : duplicate_source
    CaseRecord ||--o{ DuplicateDecision : candidate_primary
    CaseRecord ||--o| InsurerHandoff : may_originate
    InsurerHandoff ||--|{ HandoffRevision : preserves
    CaseRecord ||--o{ PersonalCaseGrant : scopes
    CaseRecord ||--o{ Representation : scopes
```

| والد یا مرجع | چندگانگی | فرزند یا مصرف‌کننده | پیوند | شاهد منبع |
| --- | --- | --- | --- | --- |
| CaseRecord | `\|\|--o\|` | AccidentFact | contains | [23](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| CaseRecord | `\|\|--o{` | Participant | records | [24](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| AccidentFact | `\|\|--o{` | CaseVehicle | involves | [25](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| Participant | `\|\|--o{` | ParticipantRole | acts_as | [26](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| CaseVehicle | `o\|--o{` | ParticipantRole | relates_to | [27](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| CaseRecord | `\|\|--o{` | CoverageRecord | records | [28](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| CaseVehicle | `o\|--o{` | CoverageRecord | relates_to | [29](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| Participant | `\|o..o{` | CoverageRecord | covered_participant | [`ParticipantRef` (X02)](tasks/TASK-025-DATA_DICTIONARY.md#26177--coveragerecord). هر پوشش صفر یا یک طرف با انتساب مستند در همان پرونده و Tenant مالک دارد. |
| CaseRecord | `\|\|--o{` | CaseHistory | preserves | [30](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| CaseRecord | `\|\|--o{` | DuplicateDecision | duplicate_source | [31](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| CaseRecord | `\|\|--o{` | DuplicateDecision | candidate_primary | [32](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| CaseRecord | `\|\|--o\|` | InsurerHandoff | may_originate | [33](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| InsurerHandoff | `\|\|--\|{` | HandoffRevision | preserves | [34](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| CaseRecord | `\|\|--o{` | PersonalCaseGrant | scopes | [35](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| CaseRecord | `\|\|--o{` | Representation | scopes | [36](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |

### DOC

K23-01/03/04/07. Request، قلم، مخاطب و زوج باید در همان X01 و والد معتبر باشند. هر `ResponseVersion` زیر همان زوج می‌تواند صفر تا چند پیوند `DocumentAttachment` داشته باشد. هر پیوند دقیقاً یک `TargetRef` نوع‌دار دارد و برای گونه پاسخ، هدف همان نسخه پاسخ است. پیوند متعلق به گونه دیگر در سمت ResponseVersion مصداق ندارد. هر پیوند دقیقاً یک `DocumentVersion` ثابت را Resolve می‌کند و استفاده مجدد از نسخه با پیوند مجاز و شاهد تعلق سنجیده می‌شود. پاسخ بدون فایل فقط با اطلاعات معتبرِ مجاز پذیرفتنی است. پاسخ متکی به فایل به فایل معتبر نیاز دارد. جایگزینی نسخه جاری سند، پیوند تاریخی را جابه‌جا نمی‌کند.

در دریافت و هر Range/Resume، حق جاری عمل، مخاطب، نسخه و والد مستقل از وجود مرجع بررسی می‌شود. Audit B بادوام پیش از نخستین داده مشمول، پاسخ خصوصی `no-store` و سیاست Hold/Retention برقرارند. مرجع در مالک DOC و در ترکیب بین‌ماژولی از Feature حل می‌شود. [فرهنگ DOC](tasks/TASK-025-DATA_DICTIONARY.md#26190--responseversion) · [شاهدهای CR-01](tasks/TASK-025-CORRECTIVE-REVISION.md#cr-01--پیوستهای-پاسخ-doc)

```mermaid
erDiagram
    CaseRef ||--o{ Document : anchors
    Document ||--o{ DocumentVersion : versions
    DocumentVersion o|--|| FileObject : fixes_bytes
    DocumentVersion ||--o{ DocumentAttachment : referenced_by
    CaseRef ||--o{ DocumentRequest : scopes
    DocumentRequest ||--|{ RequestItem : has
    DocumentRequest ||--|{ RequestRecipient : addresses
    RequestItem ||--|{ ItemRecipient : assigned_item
    RequestRecipient ||--|{ ItemRecipient : assigned_recipient
    ItemRecipient ||--o{ ResponseVersion : answers
    ResponseVersion o|--o{ ItemHistory : reviews_exact_version
    ItemRecipient ||--|{ ItemHistory : preserves
    DocumentRequest ||--|{ RequestHistory : preserves
    RequestHistory }o..o{ ItemRecipient : affectsPairs
    ResponseVersion |o..o{ DocumentAttachment : targetsExactResponse
```

| والد یا مرجع | چندگانگی | فرزند یا مصرف‌کننده | پیوند | شاهد منبع |
| --- | --- | --- | --- | --- |
| CaseRef | `\|\|--o{` | Document | anchors | [57](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| Document | `\|\|--o{` | DocumentVersion | versions | [58](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| DocumentVersion | `o\|--\|\|` | FileObject | fixes_bytes | [59](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| DocumentVersion | `\|\|--o{` | DocumentAttachment | referenced_by | [60](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| CaseRef | `\|\|--o{` | DocumentRequest | scopes | [61](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| DocumentRequest | `\|\|--\|{` | RequestItem | has | [62](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| DocumentRequest | `\|\|--\|{` | RequestRecipient | addresses | [63](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| RequestItem | `\|\|--\|{` | ItemRecipient | assigned_item | [64](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| RequestRecipient | `\|\|--\|{` | ItemRecipient | assigned_recipient | [65](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| ItemRecipient | `\|\|--o{` | ResponseVersion | answers | [66](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| ResponseVersion | `o\|--o{` | ItemHistory | reviews_exact_version | [67](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| ItemRecipient | `\|\|--\|{` | ItemHistory | preserves | [68](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| DocumentRequest | `\|\|--\|{` | RequestHistory | preserves | [69](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| RequestHistory | `}o..o{` | ItemRecipient | affectsPairs | [314](tasks/TASK-023-DATA_DICTIONARY.md) |
| ResponseVersion | `\|o..o{` | DocumentAttachment | targetsExactResponse | [TargetRef و نسخه ثابت](tasks/TASK-023-DATA_DICTIONARY.md#documentattachment) · [AttachmentRefs](tasks/TASK-023-DATA_DICTIONARY.md#responseversion) |

### ASM

K23-01/03/04/05/09. حداکثر یک نوبت غیرپایانی در X01 و یک تخصیص فعال در نوبت. Pointer گزارش تغییرپذیر و مرجع نسخه مصرف‌شده ثابت است. مقصد ReportVersion در پیوست فقط برای گونه گزارش لازم است.

```mermaid
erDiagram
    CaseRef ||--o{ AssessmentRound : scopes
    AssessmentRound o|--o{ AssessmentRound : earlier_round
    AssessmentRound ||--o{ AssessmentScopeItem : targets
    AssessmentRound ||--o{ AssessmentOffer : publishes
    AssessmentRound ||--o{ AssessmentAssignment : has
    AssessmentOffer o|--o| AssessmentAssignment : awards
    AssessmentRound ||--o| AssessmentReport : holds
    AssessmentReport ||--o{ ReportVersion : versions
    AssessmentAssignment ||--o{ ReportVersion : authorizes
    AssessmentRound ||--|{ AssessmentHistory : preserves
    ReportVersion o|--o{ AssessmentHistory : reviews_version
    AssessmentReport |o..o| ReportVersion : pointsToApproved
    ReportVersion |o..o{ DocumentAttachment : targetsExactVersion
```

| والد یا مرجع | چندگانگی | فرزند یا مصرف‌کننده | پیوند | شاهد منبع |
| --- | --- | --- | --- | --- |
| CaseRef | `\|\|--o{` | AssessmentRound | scopes | [90](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| AssessmentRound | `o\|--o{` | AssessmentRound | earlier_round | [91](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| AssessmentRound | `\|\|--o{` | AssessmentScopeItem | targets | [92](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| AssessmentRound | `\|\|--o{` | AssessmentOffer | publishes | [93](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| AssessmentRound | `\|\|--o{` | AssessmentAssignment | has | [94](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| AssessmentOffer | `o\|--o\|` | AssessmentAssignment | awards | [95](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| AssessmentRound | `\|\|--o\|` | AssessmentReport | holds | [96](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| AssessmentReport | `\|\|--o{` | ReportVersion | versions | [97](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| AssessmentAssignment | `\|\|--o{` | ReportVersion | authorizes | [98](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| AssessmentRound | `\|\|--\|{` | AssessmentHistory | preserves | [99](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| ReportVersion | `o\|--o{` | AssessmentHistory | reviews_version | [100](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |
| AssessmentReport | `\|o..o\|` | ReportVersion | pointsToApproved | [381](tasks/TASK-023-DATA_DICTIONARY.md) |
| ReportVersion | `\|o..o{` | DocumentAttachment | targetsExactVersion | [109](26-CASE_DOCUMENTS_ASSESSMENT_DATA_MODEL.md) |

### CLM و پاسخ

K24-01/02/05. X04 از نسخه تثبیت‌شده و مقصد همان درخواست. یک نتیجه مؤثر برای گذار UnderReview همان نسخه.

```mermaid
erDiagram
    CaseRef ||--o{ ClaimRequest : scopes
    ClaimRequest |o--o{ ClaimRequest : precedes
    ClaimRequest ||--o{ ClaimVersion : owns
    ClaimRequest ||--|{ ClaimTransition : records
    ClaimVersion ||--o{ ClaimVersionItem : binds
    ClaimVersion ||--o{ ClaimVersionDocument : binds
    ReportVersionRef |o--o{ ClaimVersion : supports
    DocumentVersionRef ||--o{ ClaimVersionDocument : identifies
    ClaimVersion |o--o{ ClaimTransition : targets
    ClaimTransition ||--o| ReviewResponse : authorizes
    ClaimVersion ||--o{ ReviewResponse : receives
    ReviewResponse ||--o{ ApprovedAmountVersion : supports
    ClaimRequest ||--o{ Objection : concerns
    ReviewResponse ||--o{ Objection : targets
    Objection ||--|{ ObjectionVersion : records
```

| والد یا مرجع | چندگانگی | فرزند یا مصرف‌کننده | پیوند | شاهد منبع |
| --- | --- | --- | --- | --- |
| CaseRef | `\|\|--o{` | ClaimRequest | scopes | [18](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ClaimRequest | `\|o--o{` | ClaimRequest | precedes | [19](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ClaimRequest | `\|\|--o{` | ClaimVersion | owns | [20](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ClaimRequest | `\|\|--\|{` | ClaimTransition | records | [21](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ClaimVersion | `\|\|--o{` | ClaimVersionItem | binds | [22](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ClaimVersion | `\|\|--o{` | ClaimVersionDocument | binds | [23](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ReportVersionRef | `\|o--o{` | ClaimVersion | supports | [24](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| DocumentVersionRef | `\|\|--o{` | ClaimVersionDocument | identifies | [25](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ClaimVersion | `\|o--o{` | ClaimTransition | targets | [26](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ClaimTransition | `\|\|--o\|` | ReviewResponse | authorizes | [27](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ClaimVersion | `\|\|--o{` | ReviewResponse | receives | [28](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ReviewResponse | `\|\|--o{` | ApprovedAmountVersion | supports | [29](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ClaimRequest | `\|\|--o{` | Objection | concerns | [30](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ReviewResponse | `\|\|--o{` | Objection | targets | [31](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| Objection | `\|\|--\|{` | ObjectionVersion | records | [32](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |

### CLM و مالی

ADR-163 احتساب پرداخت بیمه‌گر در `Valid` و کنترل جداگانه خاتمه تا تطبیق یا رفع معتبر را تثبیت کرد. ADR-165 تکلیف ثبت مستقیم، پرونده‌های قدیمی و عدم سرایت تأیید به نسخه تازه را روشن کرد. کفایت نگهداری و بازخوانی شاهد مثبت نسخه‌دار زیر Guard همچنان باز است. [حکم جاری در مدل مالی](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md#ثبت-مستقیم-و-شاهد-نسخه-طبق-adr-165)

K24-01–05. والد هر اثر و سهم در یک درخواست و برش معتبر. نسخه پرداخت Void نامؤثر است. ApprovedShare با قلم و گیرنده مشخص مرتبط است. در یال `decomposesB`، بازه عمومی اجزا `0..*` است. طبق K24-03، هر `PaymentVersion` در وضعیت `Valid` باید `1..*` جزء ثابت مثبت داشته باشد. برابری جمع دقیق اجزا با مبلغ همان نسخه در مرز Commit کنترل می‌شود.

در همین نما، `PaymentRecord` یک مؤلفه تابع `PaymentReviewHistory` با ۰..چند مدخل دارد. هر مدخل دقیقاً به یک `PaymentVersion` ثابت از نسخه‌های همان والد در یال `records`، انتساب H02 و نسخه مدرک خصوصی DOC مقید است. CASE نتیجه همان نسخه و مانع را از برش جاری CLM زیر Guard می‌خواند. Restore همین پیوندها را با برش Manifest تطبیق می‌دهد. نمایش مؤلفه در توضیح همان مالک و یال موجود است. موجودی ۷۹ نامزد و شمار ۱۲ نمای ERD و ۱۴۱ رابطه متنی/جدولی برقرارند و D03/D07 مستقل‌اند. [فرهنگ مؤلفه](tasks/TASK-025-DATA_DICTIONARY.md#مؤلفه-paymentreviewhistory) · [قرارداد Guard و Restore](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md#شاهد-منطقی-تطبیق-طبق-adr-169)

```mermaid
erDiagram
    ClaimRequest ||--o{ ApprovedAmountVersion : owns
    ApprovedAmountVersion ||--o{ ApprovedShare : defines
    ClaimVersionItem ||--o{ ApprovedShare : identifies
    ParticipantRef ||--o{ ApprovedShare : refers
    ClaimRequest ||--o{ PaymentRecord : scopes
    ParticipantRef ||--o{ PaymentRecord : identifiesCurrentRecipient
    PaymentRecord ||--|{ PaymentVersion : records
    ParticipantRef |o--o{ PaymentVersion : preservesRecipient
    ApprovedAmountVersion |o--o{ PaymentVersion : anchorsEffect
    ClaimRequest ||--o{ Discrepancy : concerns
    PaymentRecord |o--o{ Discrepancy : anchors
    Discrepancy ||--|{ DiscrepancyVersion : records
    PaymentVersion ||--o{ PaymentAllocation : decomposesB
    ApprovedShare ||--o{ PaymentAllocation : allocatesB
```

| والد یا مرجع | چندگانگی | فرزند یا مصرف‌کننده | پیوند | شاهد منبع |
| --- | --- | --- | --- | --- |
| ClaimRequest | `\|\|--o{` | ApprovedAmountVersion | owns | [44](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ApprovedAmountVersion | `\|\|--o{` | ApprovedShare | defines | [45](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ClaimVersionItem | `\|\|--o{` | ApprovedShare | identifies | [46](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ParticipantRef | `\|\|--o{` | ApprovedShare | refers | [47](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ClaimRequest | `\|\|--o{` | PaymentRecord | scopes | [48](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ParticipantRef | `\|\|--o{` | PaymentRecord | identifiesCurrentRecipient | [49](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| PaymentRecord | `\|\|--\|{` | PaymentVersion | records | [50](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ParticipantRef | `\|o--o{` | PaymentVersion | preservesRecipient | [51](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ApprovedAmountVersion | `\|o--o{` | PaymentVersion | anchorsEffect | [52](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| ClaimRequest | `\|\|--o{` | Discrepancy | concerns | [53](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| PaymentRecord | `\|o--o{` | Discrepancy | anchors | [54](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| Discrepancy | `\|\|--\|{` | DiscrepancyVersion | records | [55](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| PaymentVersion | `\|\|--o{` | PaymentAllocation | decomposesB | [یال عمومی ۷۷](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md#مقایسه-تاریخی-a-و-مدل-منتخب-b-محدودشده) · [قید K24-03](tasks/TASK-025-DATA_DICTIONARY.md#قیود-و-قصد-index) |
| ApprovedShare | `\|\|--o{` | PaymentAllocation | allocatesB | [78](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |

### مشترک و عملیات

K24-05/06/07. Operation/Attempt/Cut قرارداد و شاهد مصرف مؤلفه است. Outbox و Audit و Receipt مرزهای دوام مستقل دارند.

```mermaid
erDiagram
    OperationRef ||--o{ OperationAttempt : correlates
    OperationRef ||--o| TechnicalReceipt : resolves
    OperationAttempt ||--o{ AuditEnvelope : attests
    OperationAttempt ||--o{ OutboxEvent : commits
    OutboxEvent ||--o{ ConsumptionWitness : deduplicates
    OutboxEvent ||--o{ Notification : supplies
    Notification ||--o{ DeliveryAttempt : tries
    CfgTarget ||--o{ CfgSnapshot : versions
    CfgTarget ||--o{ FeatureFlag : scopes
    FeatureFlag ||--|{ FeatureFlagVersion : versions
    AuthoritativeCut ||--o{ ExportJob : freezes
    RestoreManifest ||--o{ RestoreWitness : inventories
    CfgTarget |o..o| CfgSnapshot : pointsToActive
    FeatureFlag |o..o| FeatureFlagVersion : pointsToActive
    AuthoritativeCut ||..o{ ReportingProjection : boundsWatermark
```

| والد یا مرجع | چندگانگی | فرزند یا مصرف‌کننده | پیوند | شاهد منبع |
| --- | --- | --- | --- | --- |
| OperationRef | `\|\|--o{` | OperationAttempt | correlates | [116](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| OperationRef | `\|\|--o\|` | TechnicalReceipt | resolves | [117](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| OperationAttempt | `\|\|--o{` | AuditEnvelope | attests | [118](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| OperationAttempt | `\|\|--o{` | OutboxEvent | commits | [119](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| OutboxEvent | `\|\|--o{` | ConsumptionWitness | deduplicates | [120](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| OutboxEvent | `\|\|--o{` | Notification | supplies | [121](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| Notification | `\|\|--o{` | DeliveryAttempt | tries | [122](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| CfgTarget | `\|\|--o{` | CfgSnapshot | versions | [123](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| CfgTarget | `\|\|--o{` | FeatureFlag | scopes | [124](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| FeatureFlag | `\|\|--\|{` | FeatureFlagVersion | versions | [125](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| AuthoritativeCut | `\|\|--o{` | ExportJob | freezes | [126](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| RestoreManifest | `\|\|--o{` | RestoreWitness | inventories | [127](27-CLAIMS_FINANCIAL_PERSISTENCE_DATA_MODEL.md) |
| CfgTarget | `\|o..o\|` | CfgSnapshot | pointsToActive | [197](tasks/TASK-024-DATA_DICTIONARY.md) |
| FeatureFlag | `\|o..o\|` | FeatureFlagVersion | pointsToActive | [218](tasks/TASK-024-DATA_DICTIONARY.md) |
| AuthoritativeCut | `\|\|..o{` | ReportingProjection | boundsWatermark | [311](tasks/TASK-024-DATA_DICTIONARY.md) |

### اتصال بین ماژول‌ها و Resolve

| مرجع داده | مالکان و مصرف | مرز تعلق و اعتبار |
| --- | --- | --- |
| X01/X02 | ORG دامنه Tenant را Resolve می‌کند. CASE پرونده و طرف را برای DOC/ASM/CLM و در Feature ارائه می‌کند. | مورد دو CaseId محلی در Tenant مستقل معتبر است. مصرف‌کننده حق جاری و نوع منبع را جدا بررسی می‌کند. |
| X03 | CASE ثبت بیمه‌گر و تحویل به کارگزاری مالک را ثبت می‌کند. | نسخه تحویل، بیمه‌گر عامل، مقصد کارگزاری و مرحله هم‌والدند. |
| X04 | CLM نسخه ثابت درخواست و بیمه‌گر مقصد را حل می‌کند. DOC با Feature احراز دامنه فایل را می‌گیرد. | X03 و X04 قراردادهای مستقل‌اند. رشته VersionId یا مقصد تنها کافی نیست. |
| مرجع ASM و DOC | ASM شاهد نسخه گزارش و تأیید را می‌دهد. DOC فراداده و بایت نسخه مجاز را می‌دهد. CLM مرجع دقیق را در نسخه خودش تثبیت می‌کند. | وابستگی معکوس معنایی DOC به CLM و ASM به DOC از Feature حل می‌شود. |
| Guard، رسید و ممیزی | Feature مرز حق جاری و برش CASE/CLM/DOC/ASM را هماهنگ می‌کند. میزبان و AUD شاهد را در دوام مصوب نگه می‌دارند. | RPT، NTF، Snapshot و Cache حقیقت خاتمه یا مجوز نمی‌شوند. |
| گزارش، اعلان و بازیابی | Outbox و قرارداد پیام پس از Commit، شاهد هم‌چرخه مصرف و نما/اعلان از ردیف‌های مالک. عملیات Manifest و شاهد مستقل دارد. | هر Resolve فقط اطلاعات کمینه مربوط را می‌دهد. |

گراف زیر یال‌های جهت وابستگی مصوب AP-02 است. ERDهای بالا مراجع داده را نشان می‌دهند. هماهنگی چند مالک در Feature انجام می‌شود و دسترسی مستقیم به Persistence ماژول دیگر بسته است. [گراف مرجع](16-MODULE_ARCHITECTURE.md#جهت-وابستگی-و-قراردادها)

```mermaid
flowchart LR
    ORG --> IAM
    CASE --> IAM
    CASE --> ORG
    ASM --> IAM
    ASM --> ORG
    ASM --> CASE
    DOC --> IAM
    DOC --> ORG
    DOC --> CASE
    DOC --> ASM
    CLM --> IAM
    CLM --> ORG
    CLM --> CASE
    CLM --> ASM
    CLM --> DOC
    CFG --> IAM
    CFG --> ORG
    NTF --> IAM
    NTF --> ORG
    AUD --> IAM
    AUD --> ORG
    RPT --> IAM
    RPT --> ORG
```

| وابسته | قرارداد خواندنی مجاز |
| --- | --- |
| IAM | — |
| ORG | IAM |
| CASE | IAM، ORG |
| DOC | IAM، ORG، CASE، ASM |
| ASM | IAM، ORG، CASE |
| CLM | IAM، ORG، CASE، ASM، DOC |
| CFG | IAM، ORG |
| NTF | IAM، ORG |
| AUD | IAM، ORG |
| RPT | IAM، ORG |

## نماهای بدیل مشروط

### ORG · بدیل مشروط D07

TenantComponent مؤلفه است. هر Brokerage واجد دامنه حداکثر یک زوج کامل TenantId و EstablishedAt دارد. X01 با TenantId حل می‌شود. تعلیق رابطه تعلق را جابه‌جا نمی‌کند.

```mermaid
erDiagram
    Organization ||--o| TenantComponent : containsStableTenant
    TenantComponent ||..o{ CaseRef : resolvesOwner
```

| والد یا مرجع | چندگانگی | فرزند یا مصرف‌کننده | پیوند | شاهد منبع |
| --- | --- | --- | --- | --- |
| Organization | `\|\|--o\|` | TenantComponent | containsStableTenant | [Stage A2](tasks/TASK-025-CONSOLIDATION-REVIEW.md#بررسی-عمیق-d03-d07-و-d02) |
| TenantComponent | `\|\|..o{` | CaseRef | resolvesOwner | [Stage A2](tasks/TASK-025-CONSOLIDATION-REVIEW.md#بررسی-عمیق-d03-d07-و-d02) |

### ASM · بدیل مشروط D03

ReportComponent مؤلفه اختیاری همان Round است. ReportVersion و Assignment مستقل‌اند و X01 و Round برای هر پیوند لازم‌اند. مرجع CLM به نسخه ثابت متصل می‌شود.

```mermaid
erDiagram
    AssessmentRound ||--o| ReportComponent : containsReport
    ReportComponent ||--o{ ReportVersion : ownsVersions
    AssessmentAssignment ||..o{ ReportVersion : authorizesSameRound
    ReportVersion |o..o{ ClaimVersion : supportsFrozenClaim
```

| والد یا مرجع | چندگانگی | فرزند یا مصرف‌کننده | پیوند | شاهد منبع |
| --- | --- | --- | --- | --- |
| AssessmentRound | `\|\|--o\|` | ReportComponent | containsReport | [Stage A2](tasks/TASK-025-CONSOLIDATION-REVIEW.md#بررسی-عمیق-d03-d07-و-d02) |
| ReportComponent | `\|\|--o{` | ReportVersion | ownsVersions | [Stage A2](tasks/TASK-025-CONSOLIDATION-REVIEW.md#بررسی-عمیق-d03-d07-و-d02) |
| AssessmentAssignment | `\|\|..o{` | ReportVersion | authorizesSameRound | [Stage A2](tasks/TASK-025-CONSOLIDATION-REVIEW.md#بررسی-عمیق-d03-d07-و-d02) |
| ReportVersion | `\|o..o{` | ClaimVersion | supportsFrozenClaim | [Stage A2](tasks/TASK-025-CONSOLIDATION-REVIEW.md#بررسی-عمیق-d03-d07-و-d02) |

E13 و AssessmentReport در مبنای ۷۹ مستقل می‌مانند. هر بدیل فقط جایگزین نگاشت مستقل همان دامنه است. ماتریس شرط‌به‌شرط و معیار توقف در [ردیابی](tasks/TASK-025-TRACEABILITY.md#احراز-شرطهای-d07-و-d03) آمده است. D02 هر دو تاریخچه را مستقل نگه می‌دارد. `RequestState` و `ItemState` نما یا مقدار مشتق‌اند. منشأ وضعیت گذار معتبر ItemHistory و تصمیم RequestHistory با زوج‌های متأثر است. شکل خواندن و شواهد رقابت طبق ADR-134 در Phase 04 و 09 وارسی می‌شوند.
