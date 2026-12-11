# مجوزها و اعلان‌های وابستگی TASK-031

**گام ۱ TASK-033 · ۲۰۲۶-۱۲-۱۱.** `Microsoft.AspNetCore.Components.Authorization` نسخه `10.0.15` به Client افزوده شد. `bunit` نسخه `2.15.2` و وابستگی‌هایش (از جمله `AngleSharp 1.10.1`، `AngleSharp.Css 1.4.1` و `AngleSharp.Diffing 1.1.1`) فقط در پروژه تست Client هستند و توزیع نمی‌شوند. مجوز اعلام‌شده در این پنج بسته MIT است. Restore با ممیزی NuGet هشدار آسیب‌پذیری نداد. صورت CycloneDX هنوز با این تغییر **بازتولید نشده** و برای بسته تحویل باز است.

**گام ۲ TASK-032 · ۲۰۲۶-۱۲-۱۰.** `Microsoft.EntityFrameworkCore.SqlServer` نسخه `10.0.16` به Host و ماژول‌های IAM، ORG، CASE، DOC و AUD افزوده شد. [صورت CycloneDX](TASK-032.cdx.json) بازتولید شد و اکنون ۷۹ بسته دارد: ۶۹ مورد MIT، ۸ مورد Apache-2.0 و همان دو مورد با مجوز اختصاصی Microsoft. بسته‌های تازه همگی MIT هستند. ممیزی NuGet هشدار آسیب‌پذیری نداد. شمارش بند بعد وضعیت پیش از گام ۲ است.

**تغییر پس از SBOM · ۲۰۲۶-۱۲-۱۰.** برای رفع [GHSA-rqwp-67g9-2w53](https://github.com/advisories/GHSA-rqwp-67g9-2w53)، بسته `Microsoft.Extensions.Validation` با ارجاع مستقیم در Client به `10.0.16` ارتقا یافت. وابستگی‌های `Microsoft.Extensions.DependencyInjection.Abstractions`، `Microsoft.Extensions.Options` و `Microsoft.Extensions.Primitives` نیز `10.0.16` شدند. فایل SBOM زیر وضعیت پیش از این تغییر را نشان می‌دهد و صورت تازه در [TASK-032.cdx.json](TASK-032.cdx.json) ثبت شد.

**وابستگی تازه TASK-032 · ۲۰۲۶-۱۲-۱۰.** `Microsoft.Data.SqlClient` نسخه `6.1.8` (همان نسخه‌ای که `Microsoft.EntityFrameworkCore.SqlServer 10.0.16` می‌خواهد) فقط در پروژه تست Integration افزوده شد. [صورت CycloneDX جدید](TASK-032.cdx.json) هر ۷۵ بسته NuGet تمام Lock Fileها را با SHA-512 و مجوز ثبت می‌کند: ۶۵ مورد MIT، ۸ مورد Apache-2.0 و ۲ مورد با **مجوز اختصاصی Microsoft**:

- `Microsoft.Data.SqlClient.SNI.runtime 6.0.3`: توزیع Object Code فقط درون برنامه و با شروط توزیع و جبران خسارت متن مجوز.
- `Microsoft.Identity.Client.NativeInterop 0.20.6`: متن مجوز محدودیت اشتراک و توزیع مستقل و شرط جمع‌آوری داده دارد.

متن کامل مجوز در پوشه هر بسته در Cache است. بررسی این دو پیش از توزیع با مالک است. ممیزی NuGet در تاریخ ثبت هشدار آسیب‌پذیری نداد.

صورت مواد نرم‌افزاری CycloneDX نسخه‌ها، SHA-512 آرشیوها، مجوز و گراف ۴۷ بستهٔ NuGet برای سه پروژهٔ Solution را ثبت می‌کند. بستهٔ ضمنی `Microsoft.NETCore.App.Runtime.Mono.browser-wasm` نسخهٔ `10.0.14` از `project.assets.json` ثبت شده است. میزبان SQL، سیستم عامل و Runtime مشترک نصب‌شدهٔ ماشین در دامنهٔ این فهرست NuGet قرار نمی‌گیرند. [SBOM](TASK-031.cdx.json)

مجوزهای اعلام‌شده در بسته‌های رسمی MIT و Apache-2.0 هستند. استفاده تجاری و توزیع طبق متن این مجوزها مجاز است. هنگام توزیع، متن مجوز، کپی‌رایت و اعلان‌های همراه مؤلفه‌های توزیع‌شده را حفظ کن. بند ۴ Apache-2.0 الزامات اعلان تغییرات و NOTICE همراه را مشخص می‌کند. [MIT](https://opensource.org/license/mit) · [Apache-2.0](https://www.apache.org/licenses/LICENSE-2.0)

برای این وارسی، ۳۷ فایل مجوز و اعلان تعبیه‌شده از Cache رسمی با نام بسته و نسخه در `.setup/third-party-notices` گردآوری شدند. `INDEX.txt` مسیر فایل‌ها و کپی‌رایت اعلام‌شده در فرادادهٔ هر بسته را نشان می‌دهد. برای بازسازی از یک Restore قفل‌شده، همین فایل‌ها را از پوشهٔ نسخه در Cache `.setup/packages` بردار و نام بسته و نسخه را حفظ کن. دامنهٔ اعلان‌های تحویل را با مؤلفه‌های موجود در خروجی انتشار تطبیق بده. [گزارش وارسی](../tasks/TASK-031-COMPLETION.md#ادامه-طبق-adr-244)
