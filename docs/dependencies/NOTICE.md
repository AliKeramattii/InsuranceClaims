# مجوزها و اعلان‌های وابستگی TASK-031

**قلم Vazirmatn · گام ۲ TASK-033 · ۲۰۲۶-۱۲-۱۱.** نسخه `33.003` از [انتشار رسمی نویسنده](https://github.com/rastikerdar/vazirmatn/releases/tag/v33.003)، مجوز SIL Open Font License 1.1. فقط فایل قلم متغیر (`fonts/webfonts/Vazirmatn[wght].woff2`) بدون تغییر محتوا با نام `Vazirmatn.woff2` همراه برنامه توزیع می‌شود و متن مجوز کنار آن (`wwwroot/fonts/OFL.txt`) است. SHA-256 آرشیو: `0a9afd41967e6f57096a56a181a23f81a2b999b62f1f2a4e4b26736580854fdb`؛ فایل قلم: `4e3fa217d38fdafc1fea4414ceb58ca5e662cf0ab5fa735a8c8c20e8b42cad92`. در CycloneDX نیست (بسته NuGet نیست). متن مجوز:

```text
Copyright 2015 The Vazirmatn Project Authors (https://github.com/rastikerdar/vazirmatn)

This Font Software is licensed under the SIL Open Font License, Version 1.1.
This license is copied below, and is also available with a FAQ at:
http://scripts.sil.org/OFL


-----------------------------------------------------------
SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007
-----------------------------------------------------------

PREAMBLE
The goals of the Open Font License (OFL) are to stimulate worldwide
development of collaborative font projects, to support the font creation
efforts of academic and linguistic communities, and to provide a free and
open framework in which fonts may be shared and improved in partnership
with others.

The OFL allows the licensed fonts to be used, studied, modified and
redistributed freely as long as they are not sold by themselves. The
fonts, including any derivative works, can be bundled, embedded,
redistributed and/or sold with any software provided that any reserved
names are not used by derivative works. The fonts and derivatives,
however, cannot be released under any other type of license. The
requirement for fonts to remain under this license does not apply
to any document created using the fonts or their derivatives.

DEFINITIONS
"Font Software" refers to the set of files released by the Copyright
Holder(s) under this license and clearly marked as such. This may
include source files, build scripts and documentation.

"Reserved Font Name" refers to any names specified as such after the
copyright statement(s).

"Original Version" refers to the collection of Font Software components as
distributed by the Copyright Holder(s).

"Modified Version" refers to any derivative made by adding to, deleting,
or substituting -- in part or in whole -- any of the components of the
Original Version, by changing formats or by porting the Font Software to a
new environment.

"Author" refers to any designer, engineer, programmer, technical
writer or other person who contributed to the Font Software.

PERMISSION & CONDITIONS
Permission is hereby granted, free of charge, to any person obtaining
a copy of the Font Software, to use, study, copy, merge, embed, modify,
redistribute, and sell modified and unmodified copies of the Font
Software, subject to the following conditions:

1) Neither the Font Software nor any of its individual components,
in Original or Modified Versions, may be sold by itself.

2) Original or Modified Versions of the Font Software may be bundled,
redistributed and/or sold with any software, provided that each copy
contains the above copyright notice and this license. These can be
included either as stand-alone text files, human-readable headers or
in the appropriate machine-readable metadata fields within text or
binary files as long as those fields can be easily viewed by the user.

3) No Modified Version of the Font Software may use the Reserved Font
Name(s) unless explicit written permission is granted by the corresponding
Copyright Holder. This restriction only applies to the primary font name as
presented to the users.

4) The name(s) of the Copyright Holder(s) or the Author(s) of the Font
Software shall not be used to promote, endorse or advertise any
Modified Version, except to acknowledge the contribution(s) of the
Copyright Holder(s) and the Author(s) or with their explicit written
permission.

5) The Font Software, modified or unmodified, in part or in whole,
must be distributed entirely under this license, and must not be
distributed under any other license. The requirement for fonts to
remain under this license does not apply to any document created
using the Font Software.

TERMINATION
This license becomes null and void if any of the above conditions are
not met.

DISCLAIMER
THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT
OF COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT. IN NO EVENT SHALL THE
COPYRIGHT HOLDER BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
INCLUDING ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, OR CONSEQUENTIAL
DAMAGES, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF THE USE OR INABILITY TO USE THE FONT SOFTWARE OR FROM
OTHER DEALINGS IN THE FONT SOFTWARE.
```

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
