# GitHub — دستورهای همکاری

از ۲۰۲۶-۱۲-۲۶ شاخهٔ ادامهٔ کار `dev/backend-continuation` است. در اسناد جای نام پیشین آمده و شناسهٔ commitها همان است.

Repository مشترک Private است. مسیر محلی مالک `C:\Projects\InsuranceClaims`؛ مسئول Backend مسیر clone خودش را استفاده کند. نام شاخه‌ها در این راهنما طرح جدید است؛ اگر موجودند از همان‌ها استفاده کنید، نه ایجاد دوباره. GitHub Desktop یا Terminal هر دو مناسب‌اند؛ Git write توسط انسان صاحب شاخه و Merge توسط مالک، مگر اجازه صریح به عامل. هر دستور را بعد از موفقیت قبلی اجرا کنید. در conflict توقف، حل با صاحب فایل؛ `git reset --hard`، `git clean -fd`، force push و بازنویسی تاریخچه ممنوع در همکاری عادی.

## مرحله 0 — هر دو نفر: حفظ همه کارهای قبلی
```powershell
 git status --short --branch
 git worktree list
 git branch -avv
 git remote -v
 git fetch origin
 git log --oneline --graph --all -20
```
آخرین SHA و شاخه خود را اعلام کنید. به‌خصوص مالک Worktreeهای `artifacts/accelerated` و شاخه Track B را بررسی کند؛ مسیر parent ممکن است ignore شده باشد ولی Worktree فایل‌های tracked مستقل دارد. از درون هر Worktree دستورهای `git status`، `git diff` و `git diff --cached` را اجرا کنید. تغییرات لازم را در همان شاخه با Commit مشخص حفظ کنید. اگر detached HEAD است ابتدا با `git switch -c backup/owner-ui-20261212` (نام آزاد) شاخه بسازید. برای سایر Worktreeها نام backup متفاوت انتخاب کنید. فایل‌ها را دقیق انتخاب کنید، نه `git add .` کور. نمونه از درون شاخه درست:
```powershell
 git add -- <reviewed-source-path> <reviewed-test-path>
 git diff --cached --stat
 git diff --cached
 git commit -m "feat(ui): preserve current UI and attachment fixes"
 git push -u origin HEAD
```
عبارت‌های داخل `<...>` را با مسیر واقعی جایگزین کنید. برای مسئول Backend نمونه پیام `feat(backend): preserve current backend work` و برای Track B `feat(ui): preserve member management work`. فقط مسیرهای معتبر سورس، تست، قرارداد، migration و اسناد مشترک؛ هرگز artifacts، log، secrets، credential، فایل مشتری یا پوشه bin/obj را اضافه نکنید. اگر در یک Worktree چند دسته کار مخلوط‌اند، ابتدا Diff را با مالک دسته‌بندی کنید. هیچ Worktree را قبل از ثبت و Push موفق پاک نکنید.

## مرحله 1 — مالک: ایجاد نقطه مشترک (فقط یک بار)
در checkout تمیز و پس از fetch، بررسی کنید که `origin/phase-06-backend` آخرین کد معتبر Backend است. SHA تاریخی `b73cd91` فقط مرجع گزارش است؛ اگر مسئول Backend Commit تازه دارد بررسی و وارد کنید. اگر develop قبلاً ایجاد شده، آن را checkout/pull و بررسی کنید و مرحله ساخت را تکرار نکنید.
```powershell
 git switch -c develop origin/phase-06-backend
 git push -u origin develop
```
اگر همین شاخه در Worktree دیگری باز است، از آن Worktree استفاده کنید. در GitHub برای تغییرات UI حفظ‌شده، PR با base=`develop` و compare=`feat/ui-polish` (یا شاخه backup/اصلاح واقعی) بسازید. اگر اصلاح محلی در شاخه مستقل است، ابتدا بررسی ancestry و Diff؛ PR شاخه شامل اصلاح یا cherry-pick فقط Commit لازم روی شاخه موقت از develop. اگر Track B بر اساس UI یکپارچه است بعد از Merge UI، PR Track B به develop یا cherry-pick Commitهای فقط Frontend با بررسی دقیق؛ Merge کل کپی آزمایشی یا worktree روی main نکنید. اگر شاخه Backend شامل Backend تازه است، PR آن به develop و بررسی تعارض‌های واقعی؛ هر تغییر فقط یک‌بار وارد شود. برای یافتن تغییراتی که قبلاً ادغام شده‌اند:
```powershell
 git log --oneline origin/develop..origin/feat/ui-polish
 git diff --stat origin/develop...origin/feat/ui-polish
```
نام شاخه را برای Track B یا Backend واقعی جایگزین کنید. Build مشترک و تست مرتبط؛ تست SQL ناموفق/skip فقط با گزارش شفاف و به عنوان integration غیرآماده‌انتشار، نه PASS، پذیرفته شود. اگر UI هنوز آماده نیست، ایجاد قراردادهای مسئول Backend و شاخه‌های کاری را منتظر نگذارید؛ بعداً PR UI کوچک را وارد develop کنید.

## مرحله 2 — مالک: نصب بسته اسناد جدید
روی develop تمیز پس از دریافت آخرین Mergeها:
```powershell
 git switch develop
 git pull --ff-only origin develop
```
ZIP را در پوشه موقت خارج Repo استخراج کنید و فایل‌های استخراج‌شده را با حفظ ساختار به ریشه Repo کپی کنید؛ فقط فایل‌های موجود در بسته را جایگزین کنید، **کل docs را حذف یا جایگزین نکنید**. از فایل‌های جاری قبل از جایگزینی Checkpoint مرحله 0 داشته باشید. اگر نام/محتوای سندی تازه‌تر شده، تاریخچه را با Git حفظ کنید. سپس:
```powershell
 git add -- PRD.md PLAN.md AGENTS.md CLAUDE.md README.md CONTEXT.md HANDOFF.md CHECKLIST.md PROGRESS.md PROMPT-BACKEND.md PROMPT-FRONTEND.md docs/AGENT_WORKFLOW.md docs/GIT_COLLABORATION.md docs/LOCAL_TESTS.md docs/handoff/backend.md docs/handoff/frontend.md
 git diff --cached --stat
 git diff --cached
 git commit -m "docs: adopt parallel backend frontend fast-delivery workflow"
 git push origin develop
```
اگر branch protection مانع Push مستقیم است از شاخه `docs/fast-delivery` و PR به develop استفاده کنید. این Push سیاست جدید را برای هر دو نفر مشترک می‌کند. در صورت محافظت شاخه، PRها را با build و بررسی کوتاه مدیریت کنید، نه دور زدن protection.

## مرحله 3 — ایجاد شاخه‌های کاری (هر نفر روی سیستم خود)
مسئول Backend پس از اعلام SHA develop:
```powershell
 git fetch origin
 git switch -c dev/backend origin/develop
 git push -u origin dev/backend
```
مالک:
```powershell
 git fetch origin
 git switch -c dev/frontend origin/develop
 git push -u origin dev/frontend
```
اگر شاخه روی Remote وجود دارد و محلی نیست: `git switch --track origin/dev/backend` یا `origin/dev/frontend`. اگر محلی موجود است: `git switch dev/backend` یا frontend و `git pull --ff-only` روی همان شاخه پس از حفظ تغییرات. هر نفر کل Repository را دارد، اما فقط مسیرهای خودش را تغییر می‌دهد. اگر مسئول Backend clone ندارد، از URL Private واقعی GitHub با حساب خودش clone کند؛ رمز/Token همکار به اشتراک گذاشته نشود.

## مرحله 4 — مسئول Backend: ارسال قرارداد، کد و تست Backend
در `dev/backend` و پس از بررسی فایل‌ها:
```powershell
 git status --short --branch
 git add -- src/Modules src/Web/InsuranceClaims.Host/wwwroot/openapi docs/handoff/backend.md
 # فایل‌های Host، Shared، tests و scripts لازم را جداگانه با مسیر دقیق add کنید.
 git diff --cached --stat
 git diff --cached
 git commit -m "feat(backend): publish case review and assessment contracts"
 git push origin dev/backend
```
مسیرهای بالا فقط نمونه برای همان قابلیت‌اند؛ اگر فایل غیرمرتبط یا حساس دیدید انتخابش نکنید. عنوان Commit را با کار واقعی هماهنگ کنید. قرارداد `CONTRACT_READY` می‌تواند به تنهایی در یک PR کوچک برود، اگر Build مشترک خراب نشود و UI آن را API آماده تلقی نکند. در GitHub New pull request: **base develop ← compare dev/backend**. مالک پس از وارسی کوتاه Merge commit (نه squash برای شاخه دائمی) را انتخاب می‌کند؛ شاخه کاری را حذف نکنید. اطلاع: `P0-04 | CONTRACT_READY/API_READY | develop SHA | openapi path | Migration | tests | blocker`.

## مرحله 5 — مالک: دریافت کار Backend و اتصال Frontend
ابتدا تغییرات خود را در dev/frontend Commit کنید (یا به روش مورد اعتماد حفظ کنید). سپس:
```powershell
 git switch dev/frontend
 git fetch origin
 git merge origin/develop
```
در conflict از صاحب فایل کمک بگیرید؛ پس از حل و build کار را ادامه دهید. برای دیدن قرارداد قبل از Merge می‌توان `git show origin/dev/backend:src/Web/InsuranceClaims.Host/wwwroot/openapi/members.json` را با مسیر قرارداد واقعی اجرا کرد؛ ترجیح Merge کوچک به develop است. فایل‌ها را تک‌تک از GitHub دانلود و overwrite نکنید؛ fetch/merge همه وابستگی‌ها و تاریخچه را هماهنگ می‌کند. اجرای Migration فقط پس از دریافت اعلام مسئول Backend و فقط DB Dev مجاز؛ تست DB مستقل.
```powershell
 git add -- src/Web/InsuranceClaims.Client tests/InsuranceClaims.Client.Tests docs/handoff/frontend.md
 # دارایی‌های بصری Host را در صورت تغییر با مسیر دقیق اضافه کنید.
 git diff --cached --stat
 git diff --cached
 git commit -m "feat(ui): connect case review and assessment pages"
 git push origin dev/frontend
```
در GitHub PR با **base develop ← compare dev/frontend**. Merge بعد از Build و smoke مرتبط. مسئول Backend نیز در dev/backend پس از حفظ تغییرات خود `git fetch origin` و `git merge origin/develop` را اجرا کند تا UI تازه را بگیرد. برای هر قابلیت مراحل 4 و 5 تکرار شوند، ترجیحاً هر 1–3 ساعت یک برش قابل Build؛ نه انتظار تا پایان روز. اگر شاخه از Remote عقب است ابتدا pull/merge؛ هیچ force push.

## مرحله 6 — تحویل اولیه
در زمان Freeze، مالک همه PRهای قابل قبول را وارد develop می‌کند؛ شاخه ناتمام/خراب وارد Release نمی‌شود. از checkout تمیز `develop`:
```powershell
 git fetch origin
 git switch develop
 git pull --ff-only origin develop
 git rev-parse HEAD
```
`docs/LOCAL_TESTS.md` را اجرا و وضعیت CHECKLIST/PROGRESS و شواهد SHA نهایی را ثبت کنید. اگر main قدیمی اختلافی غیر از این کارها دارد، PR از develop به main را قبل از Merge بررسی کنید؛ `main` را reset نکنید. در GitHub **base main ← compare develop**؛ فقط وقتی مالک نسخه اولیه و حدود آن را پذیرفت، Merge. سپس:
```powershell
 git switch main
 git pull --ff-only origin main
 git rev-parse HEAD
 git tag -a v1.0.0-preview.1 -m "First delivery; see documented limitations"
 git push origin v1.0.0-preview.1
```
اگر tag موجود است، شماره تازه انتخاب کنید، overwrite نکنید. در GitHub Release همان tag با Publish artifact (بدون Secrets) و فهرست محدودیت‌ها. نسخه اولیه ناقص را V1 production-ready ننامید. اگر main برای نسخه عملیاتی محافظت می‌شود و RC آماده نیست، از `develop` یا شاخه `release/preview-1` با tag روی SHA تحویل استفاده کنید و main را تغییر ندهید؛ گزارش به کارفرما صریح باشد. Merge/Tag/Push را پس از مشاهده وضعیت واقعی انجام دهید.
