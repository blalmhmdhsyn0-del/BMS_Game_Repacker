# BMS Game Repacker

**BMS Game Repacker** is a modern, lightweight, and user-friendly Graphical User Interface (GUI) frontend designed to simplify and automate the game repacking and high-ratio compression workflow on Windows. 

Built with C# and WPF (.NET Framework 4.8), it includes an **Inno Setup** installer script for building a standalone setup package with matching branding.

![BMS Game Repacker Screenshot](screenshot.png)

---

## ✨ Features

- **Modern & Clean GUI:** Intuitive WPF interface designed for easy configuration without needing to memorize complex command-line arguments.
- **High-Ratio Compression Pipeline:** Seamlessly orchestrates industry-standard precompressors, deduplicators, and compressors.
- **Process Management:** Built-in real-time logging, pause/resume support, and clean process termination (`taskkill`) to prevent hung background workers.
- **Zero-Dependency Runtime:** Targets `.NET Framework 4.8` (x64), running natively out-of-the-box on Windows 10 and Windows 11 without requiring additional runtime downloads.
- **Inno Setup Installer:** Includes the `.iss` script to bundle the GUI along with all 127 required compression binaries, create desktop shortcuts, and provide an auto-launch option.

---

## 🚀 Getting Started (For Users)

1. Go to the **[Releases](https://github.com)** page of this repository.
2. Download the latest **`BMS_Repacker_Setup.exe`** installer.
3. Run the installer, choose your installation directory, and select your shortcut/launch preferences.
4. Launch **BMS Game Repacker** and start compressing!

---

## 🛠️ Building from Source (For Developers)

This repository contains **only the open-source C# code** for the main GUI (`BMS_Game_Repacker`) and the **Inno Setup script** (`.iss`). Third-party compression binaries are excluded from the source tree.

### Prerequisites
- **OS:** Windows 10 / 11 (64-bit)
- **IDE:** Visual Studio 2019 or 2022
- **SDK:** .NET Framework 4.8 Developer Pack
- **Installer Compiler:** Inno Setup 6 (to compile the `.iss` script)

### Build Instructions
1. Clone the repository:
   ```bash
   git clone https://github.com
   ```
2. Open `BMS_Game_Repacker.sln` in **Visual Studio**.
3. Set the solution configuration to **`Release`** and platform to **`x64`**.
4. Build the solution (`Ctrl + Shift + B`).
5. *Note:* To run the compiled binary directly or compile the `.iss` installer script, ensure the required external compression tools directory is placed in the expected path alongside the executable.

---

## 🙏 Credits & Third-Party Tools

**BMS Game Repacker** acts strictly as a graphical frontend wrapper and does not claim ownership over the underlying compression engines. Special thanks to the original developers of the external tools utilized in the repacking pipeline (such as FreeArc, SREP, XTool, LOLZ, 7-Zip, and their respective plugins).

---

## 📄 License

This project's source code and installer script are licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

---
---

<div dir="rtl">

# أداة BMS Game Repacker

**BMS Game Repacker** هي واجهة رسومية (GUI) حديثة وخفيفة وسهلة الاستخدام، صُممت لتبسيط وأتمتة عملية ضغط الألعاب وتجميعها (Repacking) بنسب ضغط عالية على نظام ويندوز.

تم تطوير الأداة بلغة C# وتقنية WPF (`.NET Framework 4.8`)، وتأتي مرفقة بسكريبت تثبيت عبر **Inno Setup** لإنشاء مثبت مستقل بنفس الهوية البصرية للأيقونة.

## ✨ المميزات

- **واجهة رسومية حديثة وبسيطة:** تصميم مريح يتيح لك ضبط إعدادات الضغط بسهولة دون الحاجة لحفظ أوامر سطر الأوامر المعقدة.
- **سلسلة ضغط احترافية:** تدير وتنسق عمل أدوات الضغط المسبق وفك التكرار والضغط النهائي بسلاسة.
- **إدارة كاملة للعمليات:** سجل حي (Log) لمتابعة سير العملية، مع دعم الإيقاف المؤقت والاستئناف، وإنهاء العمليات الخلفية بأمان.
- **تعمل بدون متطلبات إضافية:** مبنية على `.NET Framework 4.8` (معمارية x64) لتعمل مباشرة على ويندوز 10 و 11 دون الحاجة لتثبيت أي حزم إضافية.
- **مثبت احترافي (Inno Setup):** يتضمن المستودع كود المثبت (`.iss`) الذي يدمج الواجهة مع أدوات الضغط الخارجية الـ 127، وينشئ اختصاراً على سطح المكتب مع خيار التشغيل التلقائي.

## 🚀 طريقة الاستخدام (للمستخدمين)

1. توجه إلى صفحة الإصدارات **[Releases](https://github.com)** في هذا المستودع.
2. حمّل أحدث نسخة من المثبت **`BMS_Repacker_Setup.exe`**.
3. شغّل المثبت، واختر مسار التثبيت وخيارات الاختصار والتشغيل التلقائي.
4. افتح برنامج **BMS Game Repacker** وابدأ الضغط مباشرة!

## 🛠️ البناء من الكود المصدري (للمطورين)

يحتوي هذا المستودع على **الكود المصدري فقط** للواجهة الرسومية (`BMS_Game_Repacker`) بالإضافة إلى **سكريبت المثبت** (`.iss`)، وتم استبعاد الملفات التنفيذية لأدوات الضغط الخارجية.

### المتطلبات:
- نظام التشغيل: Windows 10 / 11 (64-bit)
- بيئة التطوير: Visual Studio 2019 أو 2022 مع حزمة `.NET Framework 4.8`
- برنامج **Inno Setup 6** (في حال الرغبة في تجميع ملف المثبت من كود `.iss`)

## 🙏 حقوق الأدوات الخارجية

تعمل أداة **BMS Game Repacker** كواجهة رسومية لتسهيل الاستخدام فقط، ولا تدّعي ملكية محركات الضغط الأساسية. كل الشكر والتقدير للمطورين الأصليين لأدوات الضغط المستخدمة (مثل FreeArc، SREP، XTool، LOLZ، 7-Zip وإضافاتها).

</div>
