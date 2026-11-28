# فرهنگ داده منطقی TASK-022

[مدل، مالکیت و ERD](../25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) · [ماتریس مصوب دسته و عمل](../13-PROPOSED_DATA_ACCESS.md) · [Audit و Idempotency](../21-API_AUDIT_ARCHITECTURE.md)

## شیوه خواندن و سیاست فیلد

شناسه هر قلم از شناسه موجودیت یا مؤلفه و نام فیلد ساخته می‌شود، مانند `E24.AccountId`. نوع `Id` مبهم و پایدار، `Ref(E/X)` مرجع همراه دامنه لازم، `Instant` زمان معتبر Backend، `Code` عضو واژگان سیاست، `Text` متن اعتبارسنجی‌شده، `Bool` منطقی، `Count` صحیح نامنفی، `Protected` شاهد محافظت‌شده و `Ref(AUD)` مرجع غیرقابل بازپخش است. عددها و مهلت‌های مصوب کنار فیلد آمده‌اند. طول قالب شناسه، شماره/شناسه ورود، نسخه Witness و متن، اندازه نمایه، الگوریتم حفاظت و نوع زمانی DB به مسئول داده/امنیت و شواهد Phase 04 وابسته‌اند. «لازم» یعنی اجباری در حالت معتبر مدل و «شرطی» همراه شرط در همان ردیف است. منشأ هر فیلد در ردیف آمده و مالک سرعنوان فقط پس از اعتبارسنجی آن را می‌پذیرد. هیچ دسته به‌خودی‌خود مجوز تولید نمی‌کند.

| کد سیاست | طبقه و عملیات فیلد | حفاظت، منشأ و نگهداری |
| --- | --- | --- |
| I | «اطلاعات هویتی» سند ۱۳. هویت پایه IAM از قرارداد کمینه می‌آید. در پرونده M/K/F و C/U دقیقاً طبق ماتریس و انتساب و حق جاری. IAM برای ساخت/اصلاح هویت فقط جریان معتبر خود را دارد. | شناسه هم فراداده حساس است. پوشاندن در Backend. تاریخچه تغییر معتبر. انتشار و مدرک معتبر مشروط به Q-007/055/057. |
| C | «اطلاعات تماس» سند ۱۳. در پرونده M/K/F/C/U فقط حسب نقش، انتساب و گیت داده. بررسی شماره ورود در IAM در مسیر عامل انجام می‌شود. | نمایش پوشانده در صورت مجوز، پاسخ کم‌افشا، ممیزی بدون شماره خام. تاریخ و مبنای نگهداری طبق Q-057. |
| G | «تنظیمات و اختیارات سازمانی» سند ۱۳ برای داده سازمانی. M/F/C/U/R/G/J فقط در جهت نقش و عمل مجاز همان سازمان. دید اشتراک و استثناها تابع عملیات مصوب است. | انتساب واقعی و دامنه معتبر، سابقه و منع X. آرشیو، مدت و Legal Hold با سیاست Q-057. |
| T | «اطلاعات عمومی پرونده» و فراداده دامنه همان پرونده. M/K/F/C/U/V تنها در خانه مجاز سند ۱۳ و مرحله لازم. سرنخ و وجود پرونده قبل از احراز به مقدار کمینه محدودند. | فقط نمای کم‌افشا پس از احراز تعلق. سابقه، نگهداری و حذف قانونی در Q-057. |
| W | «مدارک هویتی، گواهینامه و نمایندگی» برای شاهد از نوع مربوط، یا «سوابق ممیزی» برای مرجع شاهد عملیاتی. شاهد/مدرک دقیق نزد مالک با نوع و طبقه معتبر. M/K/F/D/C/R فقط در خانه مصوب، با گیت لازم و حق مستقل دریافت. | مرجع مبهم و نوع/نسخه به جای بایت یا متن مدرک. شاهد مستقل Q-050/055 و مبنا/مدت/Legal Hold طبق Q-057. شواهد A/B بادوام. |
| A | «سوابق ممیزی». Append فقط سامانه. F/D در مسیر سراسری مصوب با هدف، اختیار و ممیزی. نمای سازمانی تا تصمیم Q-026 بسته. | حداقل انتساب، شاهد A/B/C و تاریخچه غیرقابل بازنویسی. مدت، Legal Hold و حذف مصوب با Q-057. |
| Z | وضعیت داخلی امنیتی/اعتبارنامه. سند ۱۳ مجوز افشای این فیلدها را نمی‌دهد. ایجاد و مصرف فقط توسط IAM در عملیات مجاز. خروجی کاربر صرفاً نتیجه کمینه همان جریان. | خام OTP/گذرواژه/مرجع bearer و شاهد خام در ذخیره ماندگار، Audit، Log و نمونه قرار نمی‌گیرند. عمر verifier/Challenge و نگهداری شاهد امنیتی از هم جداست. مانایی، چرخش و سیاست نگهداری در Q-005/026/057 و Phase 04. |

**قواعد مشترک.** M، K، F و D چهار کنترل مجزا هستند. این فرهنگ فیلد هیچ D مستقلی برای مرجع، محتوای مدرک، گزینش اداری یا خروجی ایجاد نمی‌کند. دانلود/Range/Export در هر دریافت تابع مالک فایل/خروجی، مجوز مستقل، وضعیت فعلی، گیت قانونی، Fresh حسب عمل و شاهد پیش‌ازافشا است. X مستقیم بسته است. در همه دسته‌ها اصلاح، ابطال و نگهداری معتبر با منشأ و تاریخچه انجام می‌شوند. برای مسیر سراسری ADR-067 گیت موردی شخصی/سازمانی روی F/D معتبر برداشته می‌شود. MFA/Fresh حسب عمل، هدف، A/B/C و Q-057 برقرارند. داده داخلی Z از سطح قابلیت مدیریتی نرم‌افزار خارج است. دسترسی به مدیریت کلید و مصرف کلید جداست. محتویات پزشکی و بانکی فیلد IAM/ORG/E24/E25 نیستند و توسط مالکان DOC/CASE/CLM با طبقه واقعی سند ۱۳، قید نیاز، مبنای معتبر و مجوز دقیق طراحی می‌شوند.

**ثبت منشأ و مبنا.** H01 و H02 به شکل مؤلفه منطقی در شواهد قابل ارجاع‌اند. H03 شرط حقوقی/نگهداری را نشان می‌دهد و قاعده حقوقی یا نگهداری تازه تعیین نمی‌کند. نگهداری، حذف قانونی/بی‌نام‌سازی، توقف حذف و افشا برای داده حساس پیش از بهره‌برداری به Q-057 وابسته‌اند. رضایت، هدف یا شاهد قانونی به‌تنهایی اعطای اختیار نیست. داده خام شاهد در Audit و جریان رویداد تکرار نمی‌شود.

## فیلدها

### E01 · Account · IAM/H

مراجع FR-027/036، ADR-057/059، AC-081.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| AccountId | Id | لازم، کلید | IAM پس از ایجاد حساب فردی | I |
| AccountStatus | Code | لازم، Active/Suspended/Inactive یا نتیجه لغو مصوب | چرخه معتبر IAM | Z |
| AccountSecurityGeneration | Id | لازم برای اثر یا ابطال | IAM هنگام رخداد امنیتی معتبر | Z |
| CreatedAt | Instant | لازم | اثر ایجاد IAM | I |

### E02 · Person · IAM/H

مراجع BR-033/036، ADR-057، Q-055.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| PersonId | Id | لازم، کلید | IAM از هویت پایه معتبر یا در بررسی | I |
| IdentityState | Code | لازم، وضعیت شاهد شخص | رسیدگی IAM، بدون اعلام کفایت قانونی | I |
| IdentityEvidenceRef | Ref(H01) | شرطی، برای نتیجه مستقل معتبر | شاهد معتبر IAM طبق Q-055 | W |
| RecordedAt | Instant | لازم | IAM | I |

### E03 · AccountPersonLink · IAM/H

مراجع FR-036، ADR-057/109، Q-027/055، AC-081.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| AccountPersonLinkId | Id | لازم، کلید | IAM هنگام ثبت ادعا | I |
| AccountId | Ref(E01) | لازم، account | IAM از حساب معتبر | I |
| PersonId | Ref(E02) | لازم، person | مرجع پایدار IAM | I |
| LinkState | Code | لازم، تعیین تأیید، بررسی، اصلاح یا لغو طبق چرخه | تصمیم معتبر IAM | I |
| IndependentEvidenceRef | Ref(H01) | شرطی، برای تأیید | مرجع مستقل IAM طبق Q-055 | W |
| EffectiveFrom | Instant | شرطی، اثر تأیید | زمان تصمیم IAM | I |
| EffectiveUntil | Instant | شرطی، پایان معلوم اثر | تصمیم یا لغو IAM | I |

### E04 · PhoneCredential · IAM/H

مراجع FR-036/045، ADR-030/057/059، Q-027، AC-035/044/081.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| PhoneCredentialId | Id | لازم، کلید و مرجع ثابت Binding | IAM در اتصال | Z |
| AccountId | Ref(E01) | لازم، binds | IAM از حساب هدف | I |
| PhoneContactRef | Protected | لازم، مقصد قابل استفاده فقط در مسیر مجاز | شماره بررسی‌شده با شاهد کنترل کانال | C |
| NormalizedPhoneKey | Protected | لازم هنگام مقایسه؛ قالب و قلمرو معوق | IAM از شماره نرمال معتبر | Z |
| BindingState | Code | لازم، جاری/تعارض/تعویض/ابطال | نتیجه IAM | Z |
| VerifiedAt | Instant | شرطی، برای Binding تأییدشده | زمان مصرف معتبر Challenge | Z |
| VerificationEvidenceRef | Ref(H01) | شرطی، برای تأیید یا تغییر معتبر | شاهد مصرف کمینه از IAM | W |
| SupersedesPhoneCredentialId | Ref(E04) | شرطی، بستن Binding قبلی همان حساب | IAM هنگام تغییر معتبر | Z |
| ValidFrom | Instant | شرطی، شروع اثر | IAM | Z |
| RevokedAt | Instant | شرطی، تعویض یا ابطال | IAM | Z |

### E05 · StaffCredential · IAM/H

مراجع FR-030/045، ADR-030/087، NFR-019.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| StaffCredentialId | Id | لازم، کلید | ثبت عامل IAM | Z |
| AccountId | Ref(E01) | لازم، authenticates | حساب فردی IAM | I |
| LoginIdentifierKey | Protected | لازم، کلید مقایسه در قلمرو ورود معتبر | IAM، قلمرو و عادی‌سازی معوق | Z |
| CredentialState | Code | لازم | گذار معتبر IAM | Z |
| PasswordVerifier | Protected | شرطی، برای عامل فعال؛ شاهد یک‌طرفه و فراداده حفاظت، قالب معوق | تنظیم یا Reset مجاز IAM | Z |
| FactorVersion | Id | لازم، نسل فعلی | IAM در تغییر/Reset | Z |
| ChangedAt | Instant | لازم | زمان اثر معتبر IAM | Z |
| RevokedAt | Instant | شرطی، ابطال عامل | IAM | Z |

### E06 · AuthenticationChallenge · IAM/H یا G

مراجع ADR-030/059/087، NFR-019، AC-044، OP-13.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| ChallengeId | Id | لازم، کلید موقت | IAM پس از درخواست معتبر | Z |
| AccountId | Ref(E01) | شرطی، targets؛ در Resolve نشده تهی | IAM از عامل/ثبت معتبر | I |
| PhoneCredentialId | Ref(E04) | شرطی، uses_binding؛ برای عامل از قبل ثبت‌شده | IAM از Binding معتبر همان حساب | Z |
| TargetContactKey | Protected | شرطی، در جریان SMS؛ مقصد محافظت‌شده مقید به هدف | IAM از ورودی معتبر یا Binding | C |
| PurposeCode | Code | لازم، ورود/تغییر/احراز تازه یا هدف مصوب بازیابی | IAM از جریان معتبر | Z |
| ContextBindingRef | Protected | لازم، هنگام ثبت اولیه زمینه پیش از حساب قابل استفاده است | IAM از زمینه معتبر احراز | Z |
| FactorEvidenceRef | Protected | شرطی، گذرواژه/عامل تکمیل‌شده در جریان مشمول | اثبات داخلی IAM برای عامل معتبر | Z |
| CaptchaResultRef | Protected | شرطی، نتیجه معتبر همان جریان مشمول | IAM پس از وارسی کنترل ضدخودکارسازی | Z |
| ChallengeGeneration | Id | لازم، نسل کنترل جایگزینی/مصرف | IAM | Z |
| OtpVerifier | Protected | شرطی، برای نسل قابل مصرف SMS، کد شش‌رقمی در کانال تحویل | شاهد کلیددار یک‌طرفه IAM | Z |
| IssuedAt | Instant | لازم | زمان معتبر صدور IAM | Z |
| ExpiresAt | Instant | لازم، برای OTP حداکثر پنج دقیقه از صدور | سیاست زمانی IAM | Z |
| ResendEligibleAt | Instant | شرطی، ۶۰ ثانیه پس از ارسال/صدور طبق سیاست | IAM از ترتیب ارسال | Z |
| FailedAttemptCount | Count | لازم برای اعمال آستانه؛ آستانه ۵ خطای متوالی | شمارنده منطقی IAM، هم‌هدف؛ Reset با Resend رد | Z |
| CooldownUntil | Instant | شرطی، ۱۵ دقیقه پس از آستانه | IAM، برای OTP و شکست گذرواژه تحت سیاست | Z |
| ChallengeState | Code | لازم، فعال/مصرف/ابطال/انقضا | IAM با شرط اتمیک و ثبت نتیجه | Z |
| ConsumedAt | Instant | شرطی، فقط پس از مصرف معتبر یک‌باره | IAM | Z |

### E07 · RecoveryRequest · IAM/H یا G

مراجع FR-036، BR-047، ADR-057/059/083، Q-055، AC-045.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| RecoveryRequestId | Id | لازم، کلید | IAM هنگام درخواست امن | Z |
| AccountId | Ref(E01) | شرطی، resolves_target؛ برای اثر بازیابی لازم | IAM پس از حل امن مرجع حساب | I |
| RequestedAt | Instant | لازم | زمان Backend IAM | Z |
| ProposedContactRef | Protected | شرطی، در تعویض شماره؛ تا تأیید مؤثر نیست | گیرنده بررسی‌شده مسیر IAM | C |
| RecoveryState | Code | لازم، بررسی/رد/تعارض/تکمیل/ابطال | رسیدگی انسانی مجاز IAM | Z |
| IndependentEvidenceRef | Ref(H01) | شرطی، برای نتیجه معتبر | شاهد مستقل Q-055 | W |
| DecisionActorRef | Ref(H02) | شرطی، برای تصمیم انسانی | بازیگر مجاز پلتفرم/IAM | A |
| ResolutionAt | Instant | شرطی، نتیجه معتبر | IAM | Z |
| RevocationScope | Code | شرطی، هنگام تغییر/Recovery مؤثر | سیاست نشست و Recovery IAM | Z |

### E08 · ReferenceSession · IAM/H یا G

مراجع ADR-059/082، NFR-014، OP-13.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| SessionId | Id | لازم، کلید داخلی و غیرقابل بازپخش | صدور معتبر IAM | Z |
| SessionReferenceVerifier | Protected | لازم در حالت قابل استفاده؛ مرجع خام بیرون از رکورد قابل مشاهده | صادرکننده مرجع مبهم سمت سرور؛ قالب Phase 04 | Z |
| AccountId | Ref(E01) | لازم، establishes | احراز معتبر IAM | I |
| ContextKind | Code | لازم، Personal/Organization/Platform | IAM و ورودی Feature | Z |
| MembershipId | Ref(E14) | شرطی، binds_context؛ فقط زمینه سازمانی | شاهد خواندنی ORG در Feature و حساب منطبق | G |
| ActingOrganizationId | Ref(E12) | شرطی، مطابق عضویت منتخب؛ هدف عمل سراسری در H02 | ORG/Feature | G |
| PlatformGrantId | Ref(E10) | شرطی، scopes_platform؛ فقط زمینه سراسری همان حساب | حق جاری IAM | Z |
| SessionGeneration | Id | لازم، چرخش و رد مرجع قبلی | IAM از گذار معتبر | Z |
| AccountGenerationAtIssue | Id | لازم، شاهد مقایسه با نسل حساب | E01 در لحظه صدور | Z |
| AuthLevel | Code | لازم، سطح عوامل معتبر | نتیجه IAM، MFA مشمول | Z |
| EstablishedAt | Instant | لازم، شروع ثابت | احراز معتبر زمینه IAM | Z |
| AbsoluteExpiresAt | Instant | لازم، ۲/۸/۴ ساعت طبق زمینه و حد مؤثر پیشین | سیاست ADR-059/082 | Z |
| LastQualifyingActivityAt | Instant | لازم، فقط فعالیت معتبر | سنجش سمت سرور IAM | Z |
| IdleExpiresAt | Instant | لازم یا محاسبه‌شدنی، ۱۵/۳۰/۱۵ دقیقه و حد مطلق | سیاست و آخرین فعالیت معتبر | Z |
| SessionState | Code | لازم، جاری/چرخیده/منقضی/لغوشده | IAM | Z |
| RevokedAt | Instant | شرطی، Logout/لغو مؤثر | IAM و سیاست دامنه | Z |
| RevocationReasonCode | Code | شرطی، در ابطال/تعلیق معتبر | IAM، بدون اطلاعات بازیابی خام | A |

### E09 · FreshAuthentication · IAM/H یا G

مراجع ADR-059/082/087، AC-044/082.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| FreshAuthId | Id | لازم، کلید | احراز تازه معتبر IAM | Z |
| SessionId | Ref(E08) | لازم، qualifies | IAM از نشست جاری | Z |
| SessionGeneration | Id | لازم، هم‌نسل نشست | IAM | Z |
| ActionScopeRef | Protected | لازم، عمل یا دامنه مصوب در همان زمینه | Feature و IAM از تصمیم معتبر | Z |
| VerifiedFactors | Code | لازم، سطح و نوع عامل بدون مقدار خام | IAM | Z |
| AuthenticatedAt | Instant | لازم | زمان معتبر IAM | Z |
| FreshUntil | Instant | لازم یا محاسبه‌شدنی، حداکثر ۵ دقیقه | سیاست ADR-059 و سقف نشست | Z |
| EvidenceRef | Ref(AUD) | شرطی، شاهد A در صورت اثر اعتبار | مرجع کمینه IAM-03 | A |

### E10 · PlatformRoleGrant · IAM/G

مراجع ADR-027/058/067/083، AC-082/083.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| PlatformGrantId | Id | لازم، کلید | IAM در فرمان حاکمیتی | Z |
| AccountId | Ref(E01) | لازم، holds | حساب نامزد احرازشده IAM | I |
| RoleCode | Code | لازم، Platform Super Admin در این مدل | سیاست نقش پلتفرمی مصوب | Z |
| AuthorityDecisionId | Ref(E11) | لازم، authorizes؛ همان نامزد | تصمیم و شاهد IAM | W |
| GrantState | Code | لازم | گذار اعطا/تعلیق/لغو | Z |
| EffectiveFrom | Instant | شرطی، اعطای معتبر پس از MFA | ثبت معتبر IAM | Z |
| EffectiveUntil | Instant | شرطی، پایان/لغو | تصمیم یا رخداد معتبر IAM | Z |

### E11 · PlatformAuthorityDecision · IAM/G

مراجع ADR-058/083/087، AC-082، OP-12.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| AuthorityDecisionId | Id | لازم، کلید | IAM | A |
| CandidateAccountId | Ref(E01) | لازم، candidate | حساب فردی نامزد | I |
| DecisionType | Code | لازم، Bootstrap/اعطای بعدی/Recovery/تعلیق یا لغو | چرخه پلتفرمی مصوب | Z |
| PlatformOwnerOrIndependentApprovalRef | Ref(H01) | شرطی، تأیید صریح اولیه یا مستقل برای حالت‌های مقرر | مرجع مجاز مالک پلتفرم | W |
| IdentityEvidenceRef | Ref(H01) | شرطی، برای اعطا یا Recovery لازم | شاهد معتبر هویت | W |
| InitiatingActorRef | Ref(H02) | لازم | بازیگر واقعی مسیر مجاز | A |
| Outcome | Code | لازم | نتیجه معتبر IAM | A |
| BootstrapClosedAt | Instant | شرطی، فقط تکمیل معتبر نخستین Bootstrap | مرز اثر IAM با AUD | Z |
| DecidedAt | Instant | شرطی، زمان اثر تصمیم | Backend IAM | A |

### E12 · Organization · ORG/O

مراجع FR-040/042/063، BR-040/043، ADR-025/028، AC-038/041.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| OrganizationId | Id | لازم، کلید | ایجاد معتبر پلتفرمی در ORG | G |
| OrganizationType | Code | لازم، Brokerage یا InsuranceCompany | تعریف معتبر ORG | G |
| DisplayName | Text | لازم برای نمایش؛ تغییرپذیر | ثبت/اصلاح مجاز ORG | G |
| AccessState | Code | لازم، Active/Suspended/Inactive | تصمیم ORG از اختیار پلتفرمی | G |
| SuspensionKind | Code | شرطی، تعلیق Commercial یا Security | تصمیم ثبت‌شده معتبر | G |
| StateEffectiveAt | Instant | لازم برای وضعیت جاری | مرز اثر ORG | G |
| AdminNominationEvidenceRef | Ref(H01) | شرطی، انتصاب اولیه بیمه‌گر | معرفی و تأیید معتبر طبق AC-038 | W |

### E13 · BrokerageTenant · ORG/T

مراجع NFR-002، ADR-029/077/110، Q-011.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| TenantId | Id | لازم، کلید دامنه | ORG هنگام ساخت زمینه کارگزاری | G |
| OrganizationId | Ref(E12) | لازم، defines_scope؛ کلید جایگزین کارگزاری | ORG و کنترل نوع Brokerage | G |
| EstablishedAt | Instant | لازم | اثر نگاشت ORG | G |

### E14 · Membership · ORG/O

مراجع FR-030/031/040، BR-031/040، ADR-025/051، AC-029/038.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| MembershipId | Id | لازم، کلید | ORG در اعطای معتبر | G |
| AccountId | Ref(E01) | لازم، joins؛ حساب موجود | قرارداد IAM به ORG | I |
| OrganizationId | Ref(E12) | لازم، admits | ORG همان سازمان عامل | G |
| MembershipState | Code | لازم، Active/Suspended/Inactive | تصمیم معتبر ORG | G |
| EffectiveFrom | Instant | شرطی، برای عضویت فعال | ثبت ORG | G |
| EffectiveUntil | Instant | شرطی، پایان/لغو | تصمیم معتبر ORG | G |
| PredecessorMembershipId | Ref(E14) | شرطی، فقط نامزد مدل دوره‌های جدا | مرجع هم‌حساب و هم‌سازمان ORG | G |

### E15 · OrganizationRole · ORG/O

مراجع FR-031/035/040، ADR-025، AC-029/033.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| RoleId | Id | لازم، کلید در سازمان | تعریف معتبر ORG | G |
| OrganizationId | Ref(E12) | لازم، defines_role | ORG با سازگاری نوع سازمان | G |
| RoleTypeCode | Code | لازم، نوع مصوب از کاتالوگ نقش | سند ۰۴ و سیاست ORG | G |
| RolePolicyVersionRef | Ref(H01) | لازم برای تعریف مؤثر | نسخه مصوب تعریف ORG | G |
| RoleState | Code | لازم، قابل اعمال یا بازنشسته طبق سیاست | مالک ORG | G |

### E16 · Permission · ORG/O

مراجع FR-035/040، BR-040، ADR-025/060/112، AC-033/038.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| PermissionId | Id | لازم، کلید در سازمان | ORG از قرارداد اعمال مصوب | G |
| OrganizationId | Ref(E12) | لازم، defines_permission؛ تعریف مرجع منطقی همان زمینه | ORG و نوع سازمان | G |
| OperationCode | Code | لازم، عمل مستقل | سیاست مصوب مالک عمل/ORG | G |
| PermittedResourceKind | Code | لازم، نوع دامنه اثر | قرارداد مصوب مالک عمل | G |
| PermissionPolicyRef | Ref(H01) | لازم برای اثر | نسخه معنای اختیار و قید تفویض | G |
| DelegationEligible | Bool | لازم، قابلیت تفویض جدا از حق اجرا | سیاست مصوب ORG، صلاحیت اشخاص جداگانه | G |

### E17 · RolePermission · ORG/O

مراجع FR-031/035، BR-040، ADR-025، AC-029/033.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| RolePermissionId | Id | لازم در الگوی کلید مستقل؛ جایگزین زوج در نسخه | ORG | G |
| RoleId | Ref(E15) | لازم، has_permission | ORG از همان OrganizationId | G |
| PermissionId | Ref(E16) | لازم، applies_to | ORG با همان دامنه و نوع عمل | G |
| RoleVersionId | Id | لازم، مرجع والد نقش و نسخه | تعریف نسخه‌دار ORG | G |
| EffectiveUntil | Instant | شرطی، حذف اثر جاری با حفظ نسخه | گذار معتبر ORG | G |

### E18 · MembershipRoleGrant · ORG/O

مراجع FR-031/040، BR-031/040، ADR-025/051، AC-038.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| RoleGrantId | Id | لازم، کلید | فرمان اعطای مجاز ORG | G |
| MembershipId | Ref(E14) | لازم، receives_role | ORG در عضویت سازگار | G |
| RoleId | Ref(E15) | لازم، granted_role | ORG از تعاریف همان سازمان | G |
| DelegationId | Ref(E19) | شرطی، در مسیر تفویضی؛ اعطای اولیه شاهد مستقل دارد | شاهد جاری سقف ORG | G |
| GrantState | Code | لازم، جاری/معلق/لغو/منقضی | تصمیم مالک ORG | G |
| EffectiveFrom | Instant | شرطی، اعطای مؤثر | زمان معتبر ORG | G |
| EffectiveUntil | Instant | شرطی، پایان یا لغو | مرز اثر ORG | G |

### E19 · Delegation · ORG/O

مراجع FR-040/063، BR-040/072، ADR-025/051، AC-038/076، Q-042.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| DelegationId | Id | لازم، کلید | ORG در ثبت فرمان معتبر | G |
| GrantorMembershipId | Ref(E14) | لازم در مسیر سازمانی، grantor | زمینه جاری اعطاکننده از ORG | G |
| GranteeMembershipId | Ref(E14) | لازم، grantee؛ همان سازمان | عضویت هدف ORG | G |
| PermissionId | Ref(E16) | لازم، bounds_action | سقف و عمل مستقل ORG | G |
| ScopeRef | Protected | لازم، عمل/منبع/حد مجاز در همان سازمان | قرارداد دامنه ORG و مالک منبع | G |
| AuthorityEvidenceRef | Ref(H01) | لازم برای اثر؛ نوع شاهد اعطای موردی باز | نسخه حق تفویض‌دهنده ORG | W |
| DelegationState | Code | لازم | گذار معتبر ORG | G |
| EffectiveFrom | Instant | شرطی برای اثر | زمان معتبر ORG | G |
| EffectiveUntil | Instant | شرطی، هرگاه اعتبار محدود یا لغو | سیاست و تصمیم جاری ORG | G |

### E20 · OrganizationRelationship · ORG/O,S

مراجع FR-032/043/063، BR-044/072، ADR-051، AC-042/076.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| OrganizationRelationshipId | Id | لازم، کلید | پیشنهاد رابطه ORG | G |
| BrokerageOrganizationId | Ref(E12) | لازم، brokerage_side و نوع Brokerage | حقیقت ORG | G |
| InsurerOrganizationId | Ref(E12) | لازم، insurer_side و نوع InsuranceCompany | حقیقت ORG | G |
| RelationshipState | Code | لازم، انتظار/فعال/تعلیق/پایان | گذار معتبر ORG | G |
| ProposalVersionId | Id | لازم، مرجع والد برای تطبیق دو تأیید | نسخه همان پیشنهاد ORG | G |
| EffectiveFrom | Instant | شرطی، فعال با دو تأیید معتبر | زمان اثر ORG | G |
| EffectiveUntil | Instant | شرطی، پایان/لغو بخش متأثر | ثبت معتبر ORG | G |

### E21 · RelationshipApproval · ORG/O,S

مراجع FR-043، BR-044، ADR-051، AC-042/076.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| RelationshipApprovalId | Id | لازم، کلید شاهد | ثبت تصمیم ORG | A |
| RelationshipId | Ref(E20) | لازم، gathers | همان پیشنهاد ORG | G |
| ProposalVersionId | Id | لازم، همان نسخه والد | ORG از E20 | G |
| ApprovalSide | Code | لازم، Brokerage یا Insurer | سمت منطبق با E20 | G |
| ApproverMembershipId | Ref(E14) | لازم، approves | عضویت مجاز فعلی همان سمت | G |
| ApprovalOutcome | Code | لازم، نتیجه مستند همان سمت | تصمیم بازیگر واقعی مجاز | G |
| DecidedAt | Instant | لازم | زمان ORG | A |

### E22 · OngoingWorkGrant · ORG/O,S

مراجع FR-063، BR-044/072، AC-042/076، Q-042/045/046/047.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| OngoingWorkGrantId | Id | لازم، کلید | تصمیم انسانی مجاز ORG | G |
| RelationshipId | Ref(E20) | لازم، limits_work | همان رابطه مبدأ با سابقه | G |
| WorkTargetRef | Ref(X01/X03/X04) | لازم، یک مرجع دقیق با مالک؛ گونه نهایی تابع Q | قرارداد معتبر CASE/CLM در Feature | T |
| BeneficiaryOrganizationId | Ref(E12) | لازم، یکی از دو سمت مرتبط | ORG و مالک عملیات | G |
| GranteeMembershipId | Ref(E14) | شرطی، limits_grantee؛ در حق شخصی سازمانی | عضویت همان سازمان ذی‌نفع | G |
| AllowedOperationCode | Code | لازم، عمل مستقل کار جاری | تصمیم محدود انسانی و قرارداد مالک | G |
| EffectiveFrom | Instant | لازم برای اثر | زمان معتبر تصمیم | G |
| EffectiveUntil | Instant | لازم برای حق جاری مدت‌دار | شاهد تصمیم موردی ORG | G |
| GrantState | Code | لازم، جاری/منقضی/لغو | ORG و کنترل اثر در مالک | G |
| AuthorityEvidenceRef | Ref(H01) | لازم برای اثر | چرخه تأیید و علت محدود ORG | W |

### E23 · SubscriptionRecord · ORG/O

مراجع FR-027/042، ADR-028، UC-016، AC-025/041.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| SubscriptionRecordId | Id | لازم، کلید | ثبت دستی ORG | G |
| OrganizationId | Ref(E12) | لازم، keeps_record؛ نوع Brokerage طبق ADR-028 | ORG برای کارگزاری دقیق | G |
| PeriodStart | Instant | لازم، شروع بازه ثبت‌شده | داده قرارداد بررسی‌شده در ORG | G |
| PeriodEnd | Instant | لازم همراه تاریخ شروع در ثبت دستی مصوب؛ پایان خودکارِ دسترسی ایجاد نمی‌کند | دوره قرارداد دستی ORG | G |
| SubscriptionStatus | Code | لازم؛ وضعیت اشتراک مستقل از وضعیت دسترسی | سند قراردادی/تصمیم معتبر پلتفرمی طبق ADR-028 | G |
| ContractEvidenceRef | Ref(H01) | شرطی، اگر ارجاع سند پایه لازم باشد | شاهد کمینه قرارداد نزد ORG | W |
| RecordedAt | Instant | لازم | ثبت/تغییر دستی ORG | A |

### E24 · PersonalCaseGrant · CASE/T,S

مراجع FR-004/037، ADR-057/067، AC-002/081/084، Q-027/055/065.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| PersonalCaseGrantId | Id | لازم، کلید در Tenant مالک | CASE در ایجاد رابطه | T |
| OwnerTenantId | Ref(E13) | لازم، کلید همراه و برابر مالک پرونده | X01 معتبر از CASE/ORG | G |
| CaseId | Ref(X01) | لازم، scopes_personal با Tenant | CASE در همان دامنه | T |
| ParticipantId | Ref(X02) | شرطی، identifies_subject؛ در Pending حل‌نشده و برای حق مؤثر در همان Case/Tenant لازم | انتساب معتبر CASE؛ پیش از حساب قابل وجود | I |
| AccountId | Ref(E01) | شرطی، binds_account؛ لازم برای حق جاری تأییدشده | قرارداد IAM و تأیید انسانی CASE | I |
| PendingContactHintRef | Protected | شرطی، در Pending/اختلاف؛ شاهد اختیار نیست | ورودی شماره از ثبت‌کننده مجاز | C |
| VerificationState | Code | لازم، PendingVerification/تأیید/اختلاف یا لغو طبق چرخه | مالک CASE | T |
| AllowedScopeRef | Protected | شرطی، برای حق مؤثر؛ در Pending صرفاً سیاست کمینه | CASE و انتساب/مرحله در Policy مصوب | T |
| VerificationEvidenceRef | Ref(H01) | شرطی، الزام برای تأیید/رفع اختلاف | شاهد مستقل حسب نیاز و دلیل مالک | W |
| ApproverActorRef | Ref(H02) | شرطی، برای تصمیم تأیید/اصلاح/لغو | Broker/Operator مجاز کارگزاری مالک طبق سیاست | A |
| EffectiveFrom | Instant | شرطی، حق تأییدشده | مرز اثر CASE | T |
| EffectiveUntil | Instant | شرطی، پایان معتبر در صورت وجود یا لغو | CASE، بدون فرض انقضای خودکار | T |

### E25 · Representation · CASE/T,S

مراجع FR-037، BR-034، ADR-035/060، Q-050/055/057، AC-084.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| RepresentationId | Id | لازم، کلید در Tenant مالک | CASE | T |
| OwnerTenantId | Ref(E13) | لازم، کلید دامنه و برابر پرونده | قرارداد ORG و مالک CASE | G |
| CaseId | Ref(X01) | لازم، scopes_representation | CASE همان Tenant | T |
| ParticipantId | Ref(X02) | شرطی، narrows_subject؛ در ارجاع به طرف همان پرونده/شخص | CASE از انتساب معتبر همان شخص | I |
| RepresentedPersonId | Ref(E02) | لازم، represented_party | هویت معتبر IAM با شاهد و انتساب CASE | I |
| RepresentativeAccountId | Ref(E01) | شرطی، acts_as_representative؛ لازم برای عمل مؤثر | حساب نماینده از IAM با احراز CASE | I |
| AuthorityEvidenceRef | Ref(H01) | شرطی، برای اثر/تأیید لازم | مرجع و شاهد معتبر Q-050/055 | W |
| AllowedOperationScopeRef | Protected | لازم در نمایندگی مؤثر، دقیق برای شخص/عمل/پرونده | تصمیم معتبر CASE طبق مرجع اختیار | T |
| RepresentationState | Code | لازم، در بررسی/معتبر/لغو/پایان | CASE | T |
| DecisionActorRef | Ref(H02) | شرطی، برای تصمیم انسانی معتبر | مرجع مجاز طبق Q-050 و سیاست | A |
| EffectiveFrom | Instant | شرطی، شروع اثر وابسته به شواهد | CASE از تصمیم معتبر | T |
| EffectiveUntil | Instant | شرطی، بازه مصوب برای اثر لازم | مدت معتبر مرجع اختیار یا لغو | T |
| ProcessingBasisRef | Ref(H03) | شرطی، برای عمل وابسته به مبنا/رضایت لازم | مالک سیاست حقوق و CASE، Q-057 | W |

### H01 · EvidenceRef و VersionedChange · مالک مفهوم و AUD در دامنه اثر

مراجع AP-06/07/08، Q-026/050/055/057.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| OwnerModuleCode | Code | لازم، مالک حقیقت | مالک صادرکننده و ثبت‌کننده | A |
| ParentReference | Protected | لازم برای مرجع نسخه/اثر؛ زوج والد/دامنه | مالک معتبر در همان زمینه | A |
| VersionOrEventId | Id | لازم، نسخه ثابت یا رخداد معتبر | مالک و AUD به تناسب | A |
| EvidenceKind | Code | لازم، نوع شاهد و طبقه معتبر | مالک شاهد و سیاست مصوب | W |
| ChangeReasonCode | Code | شرطی، عملیات نیازمند دلیل | بازیگر مجاز، کد یا مرجع کمینه | A |
| EffectiveAt | Instant | لازم برای اثر ثبت‌شده | زمان Backend در مرز اثر | A |
| ActorEvidenceRef | Ref(H02) | لازم برای اثر/تصمیم منتسب | Backend از Actor واقعی | A |
| PriorVersionRef | Protected | شرطی، برای گذار از نسخه قبلی همان والد | تاریخچه مالک و ثبت اصلاح/ابطال | A |
| AuditEventRef | Ref(AUD) | شرطی، برای عملیات دارای A یا B لازم | AUD با مرجع غیرقابل بازپخش | A |

### H02 · ActorEvidence · مالک اثر و AUD در دامنه جاری

مراجع ADR-027/058/060/067، AP-07/08، Q-026/057.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| ActualActorAccountId | Ref(E01) | شرطی، برای عمل انسانی لازم | IAM از نشست معتبر؛ از بدنه درخواست پذیرفته نمی‌شود | A |
| ServiceActorRef | Protected | شرطی، در اجرای Job با اصل رخداد | میزبان از قرارداد اجرای مجاز | A |
| ActorContextCode | Code | لازم، شخصی/سازمانی/سراسری یا اجرای خدمت | Feature و IAM از زمینه معتبر | A |
| EffectiveAuthorityRef | Protected | شرطی، شاهد نسخه حق در اثر محافظت‌شده | مالک حقیقت معتبر و Feature | A |
| OwnerTenantId | Ref(E13) | شرطی، برای اثر Tenant | مالک منبع | A |
| ActingOrganizationId | Ref(E12) | شرطی، برای عمل سازمانی یا اقدام به نیابت | ORG و زمینه مجاز Backend | A |
| TargetOrganizationId | Ref(E12) | شرطی، مقصد یا هدف عمل در صورت وجود | مالک عملیات CASE/CLM/ORG | A |
| PurposeCodeOrRef | Protected | شرطی، برای عمل حساس مشمول لازم | Backend طبق هدف اظهارشده و مجاز، کمینه | A |
| PolicyVersionRef | Protected | لازم برای تصمیم مجوز ماندگار | سیاست نسخه‌دار و شاهد کنترل | A |

### H03 · LegalBasisAndRetentionRef · مالک داده و سیاست حقوقی

مراجع ADR-036/060/067، Q-007/026/050/055/057، AC-084.

| فیلد | نوع | الزام و نقش کلید | منشأ و شاهد | سیاست |
| --- | --- | --- | --- | --- |
| ProcessingBasisRef | Protected | شرطی، وقتی پردازش نیازمند مبنای معتبر است | مرجع حقوق و حریم خصوصی مصوب | W |
| ConsentEvidenceRef | Ref(H01) | شرطی، فقط در سیاست وابسته به رضایت؛ لغو به سابقه اضافه می‌شود | ثبت معتبر مالک و شاهد رضایت | W |
| RetentionPolicyRef | Protected | شرطی، برای داده مشمول باید سیاست معتبر مشخص شود | مالک داده و مسئول حقوق | W |
| LegalHoldRef | Protected | شرطی، در توقف حذف معتبر | مرجع مجاز حقوقی، بدون حذف سابقه | W |
| DeletionOrRestrictionWitnessRef | Ref(AUD) | شرطی، فقط هنگام اجرای حکم مجاز | مالک داده و AUD با مبنا و کنترل Hold | A |

## فیلدهای لازم در قرارداد مرحله مقصد

| مرجع | فیلدهای قرارداد و الزام | مالک و سیاست | منشأ |
| --- | --- | --- | --- |
| X01 | `OwnerTenantId` از نوع Ref(E13)، `CaseId` از نوع Id؛ هر دو لازم و زوج مرجع دامنه. | CASE/T، T/G | مالک ثابت پرونده طبق AC-001/087. |
| X02 | `CaseRef` از نوع Ref(X01)، `ParticipantId` از نوع Id و `ParticipationKind` از نوع Code لازم، `PersonId` از نوع Ref(E02) شرطی هنگام احراز. | CASE/T، T/I | انتساب و منشأ معتبر CASE طبق BR-033 و AC-032. |
| X03 | `HandoffVersionRef` از نوع Ref(H01)، `CaseRef` از نوع Ref(X01)، `RegisteringInsurerId` و `DestinationBrokerageId` از نوع Ref(E12)، `HandoffState` از نوع Code همگی برای اثر لازم. | CASE/T,S، T/G/A | مالک تحویل با سازمان ثبت‌کننده و مالک مقصد طبق AC-030/076/087. |
| X04 | `ReferralVersionRef` از نوع Ref(H01)، `CaseRef` از نوع Ref(X01)، `DestinationInsurerId` از نوع Ref(E12) و `ReferralState` از نوع Code، همگی برای اثر لازم. | CLM/T,S، T/G/A | قرارداد نسخه ثابت مقصد طبق FR-035 و AC-033/057/067. |

تجمیع یا تجزیه فیزیکی این فیلدها و سازوکار ذخیره‌سازی در Phase 04 و Taskهای مقصد بررسی می‌شود. مؤلفه‌های H01/H02/H03 به معنای جدول جداگانه نیستند. کاربرد هرکدام از نوع رخداد و حکم مصوب می‌آید. فیلدهای حالت موقت، نگهبان نسل، شمارنده و زمان را می‌توان در Store مناسب حفاظت کرد. سیاست شمارنده و مهلت شکست گذرواژه در مسیر E05 نیز معتبر است و الزام به ایجاد ردیف Challenge پیامکی برای گذرواژه تنها ندارد. شواهد تغییر حالت امنیتی، ابطال و ترتیب اثر به دوام موردنیاز سیاست وابسته‌اند.

[گیت فیلد Q-007 و شرایط Q-050/055/057](../10-OPEN_QUESTIONS.md) · [رده و اجازه عمل](../13-PROPOSED_DATA_ACCESS.md) · [مدل و قیود](../25-IDENTITY_ORGANIZATION_TENANT_DATA_MODEL.md) · [شواهد و نمونه‌ها](TASK-022-TRACEABILITY.md)

