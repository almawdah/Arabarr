# Docker Compose · تثبيت Arabarr

**Linux (AMD64 / ARM64) · Docker Engine + Compose v2 or later · Bash · curl**
[العربية](../../README.md) · [English overview](../../docs/english.md)

### تشغيل الصورة الجاهزة · Quick start

يختار Docker تلقائيًا نسخة AMD64 لأجهزة Intel وAMD ذات 64 بت، أو ARM64 لأجهزة مثل Raspberry Pi بنظام 64 بت وبعض أجهزة NAS. شغّل الأوامر بحساب عادي يقدر يستخدم Docker. تحتاج Compose وBash وcurl. إذا عندك نسخة سابقة، انتقل مباشرة إلى خطوات التحديث.

Docker selects the Linux AMD64 or ARM64 image automatically. Both use the same tag.

Run this once from a directory where you want a **new** Arabarr installation. This command stops if the target already exists. The container starts on loopback only. No sign-in to GitHub or local build is needed.

```bash
(
  set -eu
  umask 077
  mkdir arabarr
  cd arabarr
  mkdir config data data/Series
  printf 'SONARR_UID=%s\nSONARR_GID=%s\n' "$(id -u)" "$(id -g)" > .env
  curl -fLsS https://github.com/almawdah/Arabarr/releases/latest/download/compose.yaml -o compose.yaml
  docker compose pull
  docker compose up -d
)
```

#### أول تسجيل دخول · First sign-in

عند تشغيل Arabarr بمجلد إعدادات فارغ، ينشئ Sonarr حساب `sonarr` ويعرض كلمة المرور الأولى في سجل الحاوية. من مجلد `arabarr` نفّذ الأمر التالي وابحث عن `with the password`. إذا لم يظهر السطر بعد، انتظر اكتمال التشغيل وأعد الأمر.

```bash
docker compose logs sonarr | grep 'with the password'
```

افتح [الواجهة](http://127.0.0.1:18991) على جهاز Docker وسجّل الدخول، ثم غيّر كلمة المرور من **Settings → General**. لا تشارك سطر كلمة المرور أو صورة للسجل. استخدم `/data/Series` لمكتبة منفصلة.

On a fresh configuration, the command above shows the generated password for `sonarr` once startup completes. Open [Arabarr](http://127.0.0.1:18991) on the Docker host and change the password in **Settings → General**. Keep startup logs private. Use a dedicated download category, library and config directory. For remote access use an SSH tunnel or a secured network connection.

#### تحديث الصورة الجاهزة · Update

من داخل مجلد `arabarr` خذ نسخة احتياطية من الإعدادات والوسائط قبل التحديث. استخدم حسابك الحالي واحتفظ بمجلد `/config` نفسه. لتثبيت نسخة محددة أضف `SONARR_IMAGE=ghcr.io/almawdah/arabarr:0.1.0-preview.11` إلى ملف `.env`. الوضع الافتراضي يستخدم `latest`.

إذا كان ملف `compose.yaml` القديم يحتوي على `platform: linux/amd64`، احذف هذا السطر من خدمة سونار حتى يختار Docker النسخة المناسبة تلقائيًا. احتفظ ببقية إعداداتك ومساراتك.

إذا استخدمت ملف Compose من إصدار سابق، يبقى ملف `initial-password` مطلوبًا ما دام ملف Compose يشير إليه. للانتقال إلى الإعداد الافتراضي، قارن ملفك مع [الملف الجديد](../../compose.yaml) وأزل إعدادات `SONARR__AUTH__` المضافة في القالب القديم وربط `sonarr_initial_password` وتعريفه فقط. احتفظ بأي إعدادات خصصتها بنفسك.

Existing accounts keep their credentials when you reuse the same `/config`. Older Compose files still require any password file they reference. To use native defaults, compare with the [current template](../../compose.yaml) and remove the old template’s `SONARR__AUTH__` overrides and both references to the `sonarr_initial_password` secret (service mount and top-level definition). Preserve your own settings.

If upgrading an older Compose file, remove `platform: linux/amd64` from the `sonarr` service to enable automatic selection. Keep your existing mounts and settings.

Back up your data first. Run these commands from your existing installation folder. The `latest` tag tracks the newest published image when you pull. To pin a specific release set `SONARR_IMAGE` in `.env`.

```bash
docker compose pull
docker compose up -d
```

### بناء اختياري من المصدر · Optional source build

### 1. جهّز مجلد تجربة منفصل

نزّل المصدر وفك الضغط. افتح الطرفية في المجلد اللي يحتوي على Dockerfile. نفّذ الخطوات بنفس الجلسة بحساب عادي. الأوامر تجهّز مجلدًا جديدًا في حسابك وتربط الواجهة بجهاز التشغيل فقط. إذا المجلد موجود مسبقًا، اختر اسمًا جديدًا.

From the extracted source root, use the same Bash session throughout. This creates a **new** test directory and binds to loopback. Use a fresh path outside the source tree.

```bash
trial="$HOME/arabarr-trial"
(
  set -eu
  umask 077
  mkdir "$trial"
  mkdir "$trial/config" "$trial/data" "$trial/data/Series"
  sed -e "s|^SONARR_UID=.*|SONARR_UID=$(id -u)|" \
      -e "s|^SONARR_GID=.*|SONARR_GID=$(id -g)|" \
      -e "s|/srv/arabarr/|$trial/|g" deploy/.env.example > "$trial/compose.env"
)
```

### 2. ابنِ الصورة وشغّلها

Build locally. The first build needs internet access and can take several minutes. No registry login is required for this source build.

```bash
docker compose --env-file "$trial/compose.env" \
  -f deploy/compose.yaml -f deploy/compose.local.yaml \
  up --build -d
```

### 3. افتح الواجهة

للتثبيت الجديد، اعرض كلمة المرور بالأمر التالي ثم اتبع خطوات أول تسجيل دخول أعلاه.

For a fresh source build, use the command below to find the generated password, then follow the first sign-in steps above.

```bash
docker compose --env-file "$trial/compose.env" \
  -f deploy/compose.yaml -f deploy/compose.local.yaml logs sonarr | grep 'with the password'
```

- Use `/data/Series` as the test root folder. Configuration lives in `/config` on local storage.
- If the host is remote, use an SSH tunnel or a properly secured network connection. Do not expose the port directly to the internet.
- عند ربط تخزينك لاحقًا، اضبط `SONARR_DATA_PATH` على المجلد الأب للمسلسلات والتنزيلات. طابق المسارات مع برنامج التحميل واستخدم فئة منفصلة. لا تستعمل قاعدة بيانات Sonarr الرئيسية.
- For an existing NAS mount, set `SONARR_DATA_PATH` to its common media/download root. The optional [NFS variant](../compose.synology.yaml) replaces the base Compose file. It requires a verified NAS address and NFSv4 export in the external env file. Check permissions first.

### إيقاف التجربة والتحديث · Stop and update

```bash
docker compose --env-file "$trial/compose.env" \
  -f deploy/compose.yaml -f deploy/compose.local.yaml down
```

Stopping leaves the bind-mounted data intact. Before upgrading, stop the service and back up your configuration and media. Extract the new source separately, match the image tag and release version to its example, and repeat step 2 with the same external configuration. For rollback restore the previous build **and** its matching configuration backup. Do not run the upstream binary updater.

سجل التغييرات في **System → Updates**. تحديث النسخة يتم عبر Docker Compose. احفظ نسخة من الإعدادات قبل كل ترقية.
