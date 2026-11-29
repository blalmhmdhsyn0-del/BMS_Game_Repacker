<div align="center">

# 📦 BMS Game Repacker

**A modern, lightweight, pure 64-bit GUI frontend designed to simplify and automate high-ratio game compression and standalone installer creation on Windows.**

**واجهة رسومية حديثة وخفيفة بمعمارية 64-بت النقية، مصممة لتبسيط وأتمتة عملية ضغط الألعاب بنسب عالية وبناء حزم التثبيت المستقلة على نظام ويندوز.**

[![Platform](https://shields.io)](https://github.com)
[![Framework](https://shields.io)](https://github.com)
[![Architecture](https://shields.io)](https://github.com)
[![License](https://shields.io)](LICENSE.txt)
[![Release](https://shields.io)](https://github.com/releases)

[English](#-english) • [العربية](#-العربية)

</div>

---

## 🖥️ Interface Preview / معاينة الواجهة

> *💡 Tip: Drag and drop your screenshot right here in the GitHub editor to replace this line!*

---

## 🇬🇧 English

### 🚀 Why BMS Game Repacker?

Unlike legacy repacking tools that rely on outdated 32-bit architectures (such as FreeArc) and suffer from memory limits, **BMS Game Repacker** is built from the ground up with **future-proof 64-bit binaries** and **memory pipe-streaming** to guarantee long-term archive reliability and stability on modern Windows systems.

### ✨ Key Features

* **🧠 Smart Game Scanner & Auto-Configuration:**
  Automatically analyzes the selected game folder, detects internal compression signatures and media files, and configures the optimal precompressor, deduplication block size, and compression settings out-of-the-box.
* **🔄 Multi-Version Oodle Auto-Detection & Fallback:**
  Automatically scans the game directory for `oo2core_*.dll` libraries, identifies the appropriate Oodle algorithm (`Kraken`, `Mermaid`, `Selkie`, `Leviathan`), and injects the matching DLL into XTool—with a built-in `oo2core_9_win64.dll` fallback if needed.
* **⚡ Pure 64-Bit High-Ratio Compression Pipeline:**
  Seamlessly orchestrates industry-standard 64-bit tools via memory streaming:
  * **Precompressors:** `XTool` (Oodle / Zlib) & `pZlib v3`
  * **Deduplicator:** `SREP64` (SuperREP)
  * **Final Compressors:** `7za (LZMA2)`, `Zstandard (zstd)`, `Brotli`, and `Lizard`
* **🎬 Optional Video Shrinking:**
  Built-in integration with `RAD Video Tools` (`.bik` / `.bk2`) and `FFmpeg` (`.mp4` / `.mkv` / `.webm`) to optionally reduce video sizes before packing.
* **💿 Automated Inno Setup Installer & Integrity Verification:**
  Automatically compiles a branded, standalone `Setup.exe` with custom cover art support and bundles **SharpSFV (SHA-256)** to verify every extracted file (`OK / BAD / MISSING`) post-installation.
* **🛠️ Full Process Control & Real-Time Raw Logs:**
  Displays live, unfiltered output directly from the underlying CLI tools alongside active RAM usage, elapsed time, **Pause/Resume** support, and clean background worker termination (`taskkill`).
* **🪶 Zero-Dependency Runtime:**
  Built with C# and WPF targeting `.NET Framework 4.8 (x64)`—runs natively on Windows 10 and Windows 11 without requiring extra runtimes.

### 📋 Requirements

* **OS:** Windows 10 or Windows 11 (64-bit)
* **Runtime:** .NET Framework 4.8 (Pre-installed on modern Windows)
* **Storage:** Free disk space equal to ~1.5x–2x the target game size for temporary processing

### 🛠️ Quick Start

1. Download the latest installer (`Setup_BMS_Game_Repacker_v1.0.0.exe`) from the **[Releases](https://github.com/releases)** page.
2. Run the setup to install the GUI along with all pre-configured 64-bit compression & setup tools.
3. Launch **BMS Game Repacker**, drag & drop your **Game Folder**, and let the **Smart Scanner** configure the optimal settings.
4. *(Optional)* Select a custom **Setup Cover Image** for the final installer.
5. Click **START REPACK** and wait for your standalone installer and `.bms` archive to be generated.

### 🏗️ Building from Source

1. Clone the repository:
   ```bash
   git clone https://github.com.git
   ```
2. Open `BMS_Game_Repacker.slnx` in **Visual Studio 2022** (or newer).
3. Ensure the target platform is set to **x64** and build the solution (`Ctrl + Shift + B`).

---

<div dir="rtl">

## 🇪🇬 العربية

### 🚀 لماذا BMS Game Repacker؟

على عكس أدوات الضغط التقليدية التي تعتمد على معمارية 32-بت القديمة (مثل FreeArc) وتعاني من قيود الذاكرة ومشاكل التوافق المستقبلية، تم بناء **BMS Game Repacker** بالكامل بالاعتماد على **أدوات 64-بت النقية** وتقنية **تدفق البيانات عبر الذاكرة (Memory Pipe-Streaming)** لضمان استقرار الأرشيفات وإمكانية فك ضغطها بأمان تام على أنظمة ويندوز الحديثة والمستقبلية.

### ✨ المميزات الرئيسية

* **🧠 الفاحص الذكي والضبط التلقائي (Smart Game Scanner):**
  يقوم بتحليل مجلد اللعبة تلقائياً فور اختياره، واكتشاف نوع الضغط الداخلي وملفات الوسائط، ثم يضبط أفضل إعدادات للمعالج المسبق وحجم كتل البيانات والضغط النهائي دون تدخل منك.
* **🔄 الاكتشاف التلقائي لمكتبات Oodle والنسخة الاحتياطية:**
  يبحث تلقائياً داخل مجلد اللعبة عن مكتبات `oo2core_*.dll`، ويحدد خوارزمية Oodle المناسبة (`Kraken`، `Mermaid`، `Selkie`، `Leviathan`)، وينسخ المكتبة المتوافقة إلى `XTool`—مع توفير مكتبة احتياطية مدمجة (`oo2core_9_win64.dll`) عند الحاجة.
* **⚡ منظومة ضغط 64-بت متكاملة عالية الكفاءة:**
  يربط بين أقوى محركات الضغط القياسية بسلاسة عبر تدفق الذاكرة:
  * **المعالجات المسبقة (Precompressors):** `XTool` (Oodle / Zlib) و `pZlib v3`
  * **إزالة التكرار (Deduplicator):** `SREP64` (SuperREP)
  * **الضغط النهائي (Final Compressors):** `7za (LZMA2)`، `Zstandard (zstd)`، `Brotli`، و `Lizard`
* **🎬 تقليص حجم الفيديوهات (اختياري):**
  دمج مدمج مع أدوات `RAD Video Tools` (لصيغ `.bik` و `.bk2`) و `FFmpeg` (لصيغ `.mp4` و `.mkv` و `.webm`) لتقليل حجم المقاطع السينمائية قبل الضغط.
* **💿 بناء المثبت التلقائي والتحقق من سلامة الملفات:**
  ينشئ ملف تثبيت مستقل (`Setup.exe`) عبر **Inno Setup** مع دعم إضافة صورة غلاف مخصصة، ويدمج أداة **SharpSFV (SHA-256)** للتحقق التلقائي من سلامة كل ملف بعد التثبيت (`OK / BAD / MISSING`).
* **🛠️ تحكم كامل وسجل عمليات حي (Real-Time Raw Logs):**
  يعرض المخرجات الحية الأصلية من أدوات الضغط مباشرة، مع مراقبة استهلاك الذاكرة والوقت المنقضي، ودعم **الإيقاف المؤقت والاستئناف (Pause/Resume)**، والإغلاق النظيف للعمليات الخلفية (`taskkill`).
* **🪶 بدون أي اعتماديات إضافية (Zero-Dependency):**
  مبني بلغة C# وواجهة WPF على إطار عمل `.NET Framework 4.8 (x64)` ويعمل مباشرة على ويندوز 10 وويندوز 11 دون الحاجة لتحميل حزم تشغيل إضافية.

### 📋 متطلبات التشغيل

* **نظام التشغيل:** Windows 10 أو Windows 11 (معمارية 64-بت)
* **بيئة التشغيل:** .NET Framework 4.8 (مدمج افتراضياً في ويندوز 10 و11)
* **المساحة التخزينية:** مساحة فارغة تعادل 1.5 إلى 2 ضعف حجم اللعبة أثناء المعالجة المؤقتة

### 🛠️ البدء السريع

1. حمّل أحدث إصدار من المثبت (`Setup_BMS_Game_Repacker_v1.0.0.exe`) من صفحة **[الإصدارات (Releases)](https://github.com/releases)**.
2. شغّل المثبت لتثبيت الواجهة الرسومية مع كافة أدوات الضغط والتثبيت الجاهزة (64-بت).
3. افتح برنامج **BMS Game Repacker**، واسحب **مجلد اللعبة** وأفلته داخل النافذة ليقوم **الفاحص الذكي** بضبط الإعدادات تلقائياً.
4. *(اختياري)* اختر **صورة غلاف (Setup Cover)** لتظهر داخل واجهة برنامج التثبيت النهائي.
5. اضغط على زر **START REPACK** وانتظر حتى يتم إنشاء ملف التثبيت والأرشيف بصيغة `.bms`.

</div>

---

## 📄 License / الترخيص

This project is licensed under the **MIT License** — see the [LICENSE.txt](LICENSE.txt) file for details.
هذا المشروع مرخص بموجب **رخصة MIT** — راجع ملف [LICENSE.txt](LICENSE.txt) لمزيد من التفاصيل.
