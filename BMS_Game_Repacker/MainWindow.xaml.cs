using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace BMS_Game_Repacker
{
    public partial class MainWindow : Window
    {
        [DllImport("ntdll.dll", PreserveSig = false)]
        private static extern void NtSuspendProcess(IntPtr processHandle);

        [DllImport("ntdll.dll", PreserveSig = false)]
        private static extern void NtResumeProcess(IntPtr processHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(int access, bool inherit, int pid);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder exeName, ref int size);

        private static string GetProcessPath(int pid)
        {
            IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
            }
            finally { CloseHandle(h); }
        }

        // Folder layout under <exe>\Tools\:
        //   Tools\Compression\Bin\               -> tar.exe, srep64.exe, pzlib.exe, SharpSFV.exe
        //   Tools\Compression\Xtool\             -> xtool.exe + DLLs (+ _libraries\oodle\oo2core_9_win64.dll fallback)
        //   Tools\Compression\Compresser\7za\    -> 7za.exe, 7za.dll, 7zxa.dll
        //   Tools\Compression\Compresser\zstd\   -> zstd.exe
        //   Tools\Compression\Compresser\lizard\ -> lizard.exe
        //   Tools\Compression\Compresser\brotli\ -> brotli.exe
        //   Tools\Video\Ffmpeg\                  -> ffmpeg.exe + DLLs
        //   Tools\Video\Radvideo\                -> radvideo64.exe
        //   Tools\Setup\                         -> ISCC.exe + SETUP.iss (+ generated cover.bmp)
        private const string HashFolderName = "_Hash";
        private const string FilesManifestName = "files.sha256";
        private const string ArchiveManifestName = "archive.sha256";
        private const long MaxLogFileBytes = 50L * 1024 * 1024; // 50 MB

        private static readonly string[] FfmpegVideoExtensions =
            { ".mp4", ".mkv", ".mov", ".m4v", ".webm" };

        private static readonly string[] BinkVideoExtensions =
            { ".bik", ".bk2", ".bik2" };

        // Only processes whose exe lives inside our Tools folder are ever paused / killed
        private static readonly string[] ToolProcessNames =
        {
            "tar", "pzlib", "xtool", "srep64",
            "7za", "zstd", "lizard", "brotli",
            "ffmpeg", "radvideo64", "ISCC"
        };

        private readonly string _rootDir;
        private readonly string _toolsDir;
        private readonly string _binDir;
        private readonly string _xtoolDir;
        private readonly string _xtoolOodleFallback;
        private readonly string _compRootDir;
        private readonly string _setupDir;
        private readonly string _ffmpegExe;
        private readonly string _radVideoExe;
        private readonly string _sharpSfvExe;
        private readonly string _logFilePath;

        private readonly object _logFileLock = new object();
        private long _logBytesWritten = 0;

        private string _gameDir;
        private string _gameName;
        private string _outputBaseDir;
        private string _coverSourcePath;
        private string _detectedOodleDll = "";
        private long _gameSizeBytes;

        private volatile Process _activeCmdProcess;
        private volatile bool _isPaused = false;
        private volatile bool _isAborted = false;
        private volatile bool _isRunning = false;
        private DateTime _startTime;
        private readonly DispatcherTimer _hwTimer;

        public MainWindow()
        {
            InitializeComponent();
            PopulateCompressorOptions();

            _rootDir = AppDomain.CurrentDomain.BaseDirectory;
            _toolsDir = Path.Combine(_rootDir, "Tools");
            _binDir = Path.Combine(_toolsDir, "Compression", "Bin");
            _xtoolDir = Path.Combine(_toolsDir, "Compression", "Xtool");
            _xtoolOodleFallback = Path.Combine(_xtoolDir, "_libraries", "oodle", "oo2core_9_win64.dll");
            _compRootDir = Path.Combine(_toolsDir, "Compression", "Compresser");
            _setupDir = Path.Combine(_toolsDir, "Setup");
            _ffmpegExe = Path.Combine(_toolsDir, "Video", "Ffmpeg", "ffmpeg.exe");
            _radVideoExe = Path.Combine(_toolsDir, "Video", "Radvideo", "radvideo64.exe");
            _sharpSfvExe = Path.Combine(_binDir, "SharpSFV.exe");
            _logFilePath = Path.Combine(_rootDir, "log.txt");

            InitLogFileState();

            _hwTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _hwTimer.Tick += HwTimer_Tick;

            Log("[INFO] BMS Game Repacker started (" + (Environment.Is64BitProcess ? "64-bit" : "32-bit") + ")");
            Log("[INFO] Tools folder : " + _toolsDir + (Directory.Exists(_toolsDir) ? "" : " (NOT FOUND)"));
            Log("[INFO] Bin folder   : " + _binDir + (Directory.Exists(_binDir) ? "" : " (NOT FOUND)"));
            Log("[INFO] XTool folder : " + _xtoolDir + (Directory.Exists(_xtoolDir) ? "" : " (NOT FOUND)"));
            Log("[INFO] SharpSFV.exe : " + (File.Exists(_sharpSfvExe) ? "found" : "NOT FOUND"));
            Log("[INFO] FFmpeg       : " + (File.Exists(_ffmpegExe) ? "found" : "NOT FOUND"));
            Log("[INFO] RadVideo64   : " + (File.Exists(_radVideoExe) ? "found" : "NOT FOUND"));
            Log("[INFO] ISCC / SETUP : " +
                (File.Exists(Path.Combine(_setupDir, "ISCC.exe")) ? "ISCC OK" : "ISCC MISSING") + " | " +
                (File.Exists(Path.Combine(_setupDir, "SETUP.iss")) ? "SETUP.iss OK" : "SETUP.iss MISSING"));
        }

        // ------------------------------------------------------------------
        //  Populate Compressor Levels & Dictionaries (Min -> Max)
        // ------------------------------------------------------------------

        private void PopulateCompressorOptions()
        {
            for (int lvl = 1; lvl <= 9; lvl++)
            {
                string label = lvl == 1 ? "1 - Fastest (-mx=1)"
                             : lvl == 5 ? "5 - Normal (-mx=5)"
                             : lvl == 9 ? "9 - Ultra (-mx=9)"
                             : lvl + " (-mx=" + lvl + ")";
                Cmb7zaLevel.Items.Add(new ComboBoxItem { Content = label, Tag = lvl.ToString() });
            }
            Cmb7zaLevel.SelectedIndex = 8;

            var dicts7z = new (string Label, string Tag)[]
            {
                ("16 MB (-md=16m)", "16m"),
                ("32 MB (-md=32m)", "32m"),
                ("64 MB (-md=64m)", "64m"),
                ("128 MB (-md=128m)", "128m"),
                ("256 MB (-md=256m)", "256m"),
                ("512 MB (-md=512m)", "512m"),
                ("1024 MB (-md=1024m) [~11 GB RAM]", "1024m")
            };
            foreach (var d in dicts7z)
                Cmb7zaDict.Items.Add(new ComboBoxItem { Content = d.Label, Tag = d.Tag });
            Cmb7zaDict.SelectedIndex = 3;

            for (int lvl = 1; lvl <= 22; lvl++)
            {
                string label = lvl == 1 ? "1 - Fastest (-1)"
                             : lvl == 3 ? "3 - Default (-3)"
                             : lvl == 15 ? "15 - High (-15)"
                             : lvl == 19 ? "19 - Max Standard (-19)"
                             : lvl >= 20 ? lvl + " - Ultra (--ultra -" + lvl + ")"
                             : lvl + " (-" + lvl + ")";
                CmbZstdLevel.Items.Add(new ComboBoxItem { Content = label, Tag = lvl.ToString() });
            }
            CmbZstdLevel.SelectedIndex = 14;

            CmbZstdWindow.Items.Add(new ComboBoxItem { Content = "Default (Auto)", Tag = "" });
            for (int w = 24; w <= 31; w++)
            {
                long mb = 1L << (w - 20);
                string sizeStr = mb >= 1024 ? (mb / 1024) + " GB" : mb + " MB";
                CmbZstdWindow.Items.Add(new ComboBoxItem
                {
                    Content = string.Format("--long={0} ({1})", w, sizeStr),
                    Tag = w.ToString()
                });
            }
            CmbZstdWindow.SelectedIndex = 4;

            for (int lvl = 10; lvl <= 49; lvl++)
            {
                string method = lvl <= 19 ? "fastLZ4"
                              : lvl <= 29 ? "LIZv1"
                              : lvl <= 39 ? "fastLZ4 + Huffman"
                              : "LIZv1 + Huffman";
                CmbLizardLevel.Items.Add(new ComboBoxItem
                {
                    Content = string.Format("-{0} ({1})", lvl, method),
                    Tag = "-" + lvl
                });
            }
            CmbLizardLevel.SelectedIndex = 39;

            var lizBlocks = new (string Label, string Tag)[]
            {
                ("-B1 (128 KB)", "-B1"),
                ("-B2 (256 KB)", "-B2"),
                ("-B3 (1 MB)", "-B3"),
                ("-B4 (4 MB - Default)", "-B4"),
                ("-B5 (16 MB)", "-B5"),
                ("-B6 (64 MB)", "-B6"),
                ("-B7 (256 MB - Max)", "-B7")
            };
            foreach (var b in lizBlocks)
                CmbLizardBlock.Items.Add(new ComboBoxItem { Content = b.Label, Tag = b.Tag });
            CmbLizardBlock.SelectedIndex = 6;

            for (int q = 0; q <= 11; q++)
            {
                string label = q == 0 ? "0 - Fastest (-q 0)"
                             : q == 5 ? "5 - Balanced (-q 5)"
                             : q == 11 ? "11 - Best (-q 11)"
                             : q + " (-q " + q + ")";
                CmbBrotliLevel.Items.Add(new ComboBoxItem { Content = label, Tag = q.ToString() });
            }
            CmbBrotliLevel.SelectedIndex = 11;

            CmbBrotliWindow.Items.Add(new ComboBoxItem { Content = "0 - Optimal Auto (-w 0)", Tag = "0" });
            for (int w = 10; w <= 30; w++)
            {
                long bytes = 1L << w;
                string sizeStr = bytes >= (1L << 30) ? (bytes >> 30) + " GB"
                               : bytes >= (1L << 20) ? (bytes >> 20) + " MB"
                               : (bytes >> 10) + " KB";
                string suffix = w >= 25 ? " [Large Window]" : "";
                CmbBrotliWindow.Items.Add(new ComboBoxItem
                {
                    Content = string.Format("{0} ({1}){2}", w, sizeStr, suffix),
                    Tag = w.ToString()
                });
            }
            CmbBrotliWindow.SelectedIndex = 15;
        }

        // ------------------------------------------------------------------
        //  UI Events
        // ------------------------------------------------------------------

        private void CompressorMode_Changed(object sender, RoutedEventArgs e)
        {
            if (Panel7zaOptions == null || PanelZstdOptions == null ||
                PanelLizardOptions == null || PanelBrotliOptions == null)
                return;

            Panel7zaOptions.Visibility = RbComp7za.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelZstdOptions.Visibility = RbCompZstd.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelLizardOptions.Visibility = RbCompLizard.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelBrotliOptions.Visibility = RbCompBrotli.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Window_PreviewDragOver(object sender, System.Windows.DragEventArgs e)
        {
            bool ok = !_isRunning && e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop);
            e.Effects = ok ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None;
            e.Handled = true;
        }

        private void Window_Drop(object sender, System.Windows.DragEventArgs e)
        {
            e.Handled = true;
            if (_isRunning) return;
            if (!e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)) return;

            string[] paths = e.Data.GetData(System.Windows.DataFormats.FileDrop) as string[];
            if (paths == null || paths.Length == 0) return;

            if (Directory.Exists(paths[0]))
                LoadGameFolder(paths[0]);
            else if (File.Exists(paths[0]) && IsImageFile(paths[0]))
                LoadCoverImage(paths[0]);
        }

        private static bool IsImageFile(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".bmp" || ext == ".jpg" || ext == ".jpeg" || ext == ".png";
        }

        private void BtnBrowseGame_Click(object sender, RoutedEventArgs e)
        {
            if (_isRunning) return;
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "Select the Game Folder to Repack";
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    LoadGameFolder(dlg.SelectedPath);
            }
        }

        private void BtnBrowseOutput_Click(object sender, RoutedEventArgs e)
        {
            if (_isRunning) return;
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "Select Output Destination Folder for the Repack";
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    _outputBaseDir = dlg.SelectedPath.TrimEnd('\\', '/');
                    TxtOutputPath.Text = _outputBaseDir;
                    Log("[INFO] Output folder set to: " + _outputBaseDir);
                }
            }
        }

        private void BtnBrowseCover_Click(object sender, RoutedEventArgs e)
        {
            if (_isRunning) return;
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Image Files|*.bmp;*.jpg;*.jpeg;*.png"
            };
            if (dlg.ShowDialog() == true)
                LoadCoverImage(dlg.FileName);
        }

        private void LoadCoverImage(string filePath)
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(filePath);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                ImgCoverPreview.Source = bmp;
                _coverSourcePath = filePath;
                Log("[INFO] Cover image loaded: " + Path.GetFileName(filePath));
            }
            catch (Exception ex)
            {
                Log("[ERROR] Invalid image file: " + ex.Message);
            }
        }

        // ------------------------------------------------------------------
        //  Game Scan
        // ------------------------------------------------------------------

        private async void LoadGameFolder(string folderPath)
        {
            string dir = folderPath.TrimEnd('\\', '/');
            string name = Path.GetFileName(dir);
            if (string.IsNullOrWhiteSpace(name) || name.Contains(":"))
            {
                System.Windows.MessageBox.Show("Please select a game folder, not a drive root.",
                    "Invalid Folder", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _gameDir = dir;
            _gameName = name;
            TxtGamePath.Text = _gameDir;
            TxtArchiveName.Text = SanitizeArchiveBaseName(_gameName);
            LblDetectedSig.Text = "Scanning game signature...";
            Log("====================================================");
            Log("[SCAN] Analyzing game folder: " + _gameName);

            try
            {
                await Task.Run(() =>
                {
                    var dirInfo = new DirectoryInfo(_gameDir);
                    var files = dirInfo.EnumerateFiles("*", SearchOption.AllDirectories).ToList();
                    _gameSizeBytes = files.Sum(f => f.Length);

                    var oodleFile = files.FirstOrDefault(f =>
                        f.Name.StartsWith("oo2core_", StringComparison.OrdinalIgnoreCase) &&
                        f.Name.EndsWith("_win64.dll", StringComparison.OrdinalIgnoreCase));
                    _detectedOodleDll = oodleFile != null ? oodleFile.Name : "";

                    int binkCount = files.Count(f => BinkVideoExtensions.Contains(f.Extension.ToLowerInvariant()));
                    int ffCount = files.Count(f => FfmpegVideoExtensions.Contains(f.Extension.ToLowerInvariant()));
                    bool hasZlib = DetectZlib(files);

                    Dispatcher.Invoke(() =>
                    {
                        double gb = _gameSizeBytes / (1024.0 * 1024.0 * 1024.0);
                        LblGameSize.Text = string.Format("Size: {0:F2} GB ({1:N0} bytes)", gb, _gameSizeBytes);

                        if (!string.IsNullOrEmpty(_detectedOodleDll) && hasZlib)
                        {
                            LblDetectedSig.Text = "Detected: Hybrid (Zlib + " + _detectedOodleDll + ")";
                            RbPreBoth.IsChecked = true;
                        }
                        else if (!string.IsNullOrEmpty(_detectedOodleDll))
                        {
                            LblDetectedSig.Text = "Detected: Oodle (" + _detectedOodleDll + ")";
                            RbPreXtool.IsChecked = true;
                        }
                        else if (hasZlib)
                        {
                            LblDetectedSig.Text = "Detected: Zlib / Deflate Streams";
                            RbPrePzlib.IsChecked = true;
                        }
                        else
                        {
                            LblDetectedSig.Text = "Detected: Raw / Custom (Try pZLib or Direct)";
                            RbPrePzlib.IsChecked = true;
                        }

                        Log(string.Format("[SCAN] Total Size: {0:F2} GB | Bink Videos: {1} | Standard Videos: {2}", gb, binkCount, ffCount));
                        if (!string.IsNullOrEmpty(_detectedOodleDll))
                            Log("[SCAN] Found Game Oodle Library: " + _detectedOodleDll);
                        else
                            Log("[SCAN] No Oodle DLL in game (oo2core_9_win64.dll fallback available for XTool).");
                    });
                });
            }
            catch (Exception ex)
            {
                LblDetectedSig.Text = "Detected: Scan failed";
                Log("[ERROR] Scan failed: " + ex.Message);
            }
        }

        private static bool DetectZlib(List<FileInfo> files)
        {
            var bigFile = files.OrderByDescending(f => f.Length).FirstOrDefault();
            if (bigFile == null || bigFile.Length <= 1024) return false;

            int size = (int)Math.Min(16L * 1024 * 1024, bigFile.Length);
            byte[] buffer = new byte[size];
            int read = 0;
            try
            {
                using (var fs = bigFile.OpenRead())
                {
                    int n;
                    while (read < size && (n = fs.Read(buffer, read, size - read)) > 0)
                        read += n;
                }
            }
            catch { return false; }

            int hits = 0;
            for (int i = 0; i < read - 64; i++)
            {
                if (buffer[i] != 0x78) continue;
                byte b = buffer[i + 1];
                if (b != 0x01 && b != 0x9C && b != 0xDA) continue;
                if ((buffer[i] * 256 + b) % 31 != 0) continue;

                if (LooksLikeZlib(buffer, read, i))
                {
                    hits++;
                    if (hits >= 3) return true;
                }
            }
            return false;
        }

        private static bool LooksLikeZlib(byte[] buf, int bufLen, int pos)
        {
            int total = 0;
            try
            {
                int len = Math.Min(65536, bufLen - pos - 2);
                if (len < 64) return false;
                using (var ms = new MemoryStream(buf, pos + 2, len))
                using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
                {
                    var tmp = new byte[4096];
                    int n;
                    while (total < 8192 && (n = ds.Read(tmp, 0, tmp.Length)) > 0)
                        total += n;
                }
            }
            catch { }
            return total >= 1024;
        }

        private static string SanitizeArchiveBaseName(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.EndsWith(".bms", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(0, s.Length - 4);
            foreach (char c in Path.GetInvalidFileNameChars())
                s = s.Replace(c, '_');
            s = s.Trim().Trim('.');
            return string.IsNullOrWhiteSpace(s) ? "BMS_ARC" : s;
        }

        // ------------------------------------------------------------------
        //  Helpers: Logging (UI + log.txt with 50 MB cap), Status, Process Control
        // ------------------------------------------------------------------

        private void InitLogFileState()
        {
            lock (_logFileLock)
            {
                try
                {
                    if (File.Exists(_logFilePath))
                    {
                        long len = new FileInfo(_logFilePath).Length;
                        if (len >= MaxLogFileBytes)
                        {
                            File.Delete(_logFilePath);
                            _logBytesWritten = 0;
                        }
                        else
                        {
                            _logBytesWritten = len;
                        }
                    }
                    else
                    {
                        _logBytesWritten = 0;
                    }
                }
                catch { _logBytesWritten = 0; }
            }
            UpdateLogSizeLabel();
        }

        private void WriteLineToLogFile(string text)
        {
            string entry = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}{2}",
                DateTime.Now, text, Environment.NewLine);

            lock (_logFileLock)
            {
                try
                {
                    if (_logBytesWritten >= MaxLogFileBytes && File.Exists(_logFilePath))
                    {
                        File.Delete(_logFilePath);
                        _logBytesWritten = 0;
                        string resetNotice = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [SYSTEM] log.txt exceeded 50 MB and was auto-deleted.{1}",
                            DateTime.Now, Environment.NewLine);
                        byte[] resetBytes = Encoding.UTF8.GetBytes(resetNotice);
                        File.AppendAllText(_logFilePath, resetNotice, Encoding.UTF8);
                        _logBytesWritten += resetBytes.Length;
                    }

                    byte[] bytes = Encoding.UTF8.GetBytes(entry);
                    File.AppendAllText(_logFilePath, entry, Encoding.UTF8);
                    _logBytesWritten += bytes.Length;
                }
                catch { }
            }
        }

        private void UpdateLogSizeLabel()
        {
            long bytes;
            lock (_logFileLock)
            {
                bytes = _logBytesWritten;
            }
            double mb = bytes / (1024.0 * 1024.0);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (LblLogFileSize != null)
                    LblLogFileSize.Text = string.Format("log.txt: {0:F2} MB / 50 MB (auto-deletes at 50 MB)", mb);
            }));
        }

        private void BtnDeleteLog_Click(object sender, RoutedEventArgs e)
        {
            lock (_logFileLock)
            {
                try
                {
                    if (File.Exists(_logFilePath))
                        File.Delete(_logFilePath);
                    _logBytesWritten = 0;
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show("Could not delete log.txt:\n" + ex.Message,
                        "Delete Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }

            TxtLog.Clear();
            TxtLog.AppendText("[INFO] log.txt deleted by user." + Environment.NewLine);
            UpdateLogSizeLabel();
        }

        private void HwTimer_Tick(object sender, EventArgs e)
        {
            TimeSpan elapsed = DateTime.Now - _startTime;
            long totalRamBytes = 0;
            foreach (var p in OurProcesses(ToolProcessNames))
            {
                try { totalRamBytes += p.WorkingSet64; } catch { }
                p.Dispose();
            }
            long ramMb = totalRamBytes / (1024 * 1024);
            LblHardware.Text = string.Format("Active RAM: {0:N0} MB | Elapsed: {1:hh\\:mm\\:ss}", ramMb, elapsed);
            UpdateLogSizeLabel();
        }

        private void Log(string text)
        {
            WriteLineToLogFile(text);
            UpdateLogSizeLabel();

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (TxtLog.LineCount > 4000)
                {
                    TxtLog.Clear();
                    TxtLog.AppendText("[log trimmed in view - full log saved in log.txt]" + Environment.NewLine);
                }
                TxtLog.AppendText(text + Environment.NewLine);
                TxtLog.ScrollToEnd();
            }));
        }

        private void UpdateStatus(string msg)
        {
            Dispatcher.Invoke(() => LblStatus.Text = "Status: " + msg);
        }

        private IEnumerable<Process> OurProcesses(string[] names)
        {
            foreach (string n in names)
            {
                foreach (var p in Process.GetProcessesByName(n))
                {
                    bool ours = false;
                    try
                    {
                        string path = GetProcessPath(p.Id);
                        ours = path != null && path.StartsWith(_toolsDir, StringComparison.OrdinalIgnoreCase);
                    }
                    catch { }

                    if (ours) yield return p;
                    else p.Dispose();
                }
            }
        }

        private int RunShellCommand(string command, string workingDir, out bool pipeErrorDetected)
        {
            bool errFlag = false;
            var psi = new ProcessStartInfo("cmd.exe", "/c \"chcp 65001 >nul && " + command + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = string.IsNullOrEmpty(workingDir) ? _rootDir : workingDir
            };

            DateTime lastStatsLog = DateTime.MinValue;
            int exitCode;
            using (var proc = new Process { StartInfo = psi })
            {
                proc.OutputDataReceived += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                    {
                        if (e.Data.IndexOf("tar.exe: Write error", StringComparison.OrdinalIgnoreCase) >= 0)
                            errFlag = true;
                        Log(e.Data);
                    }
                };
                proc.ErrorDataReceived += (s, e) =>
                {
                    if (string.IsNullOrEmpty(e.Data)) return;
                    if (e.Data.IndexOf("tar.exe: Write error", StringComparison.OrdinalIgnoreCase) >= 0)
                        errFlag = true;
                    if (e.Data.StartsWith("frame=", StringComparison.OrdinalIgnoreCase) ||
                        e.Data.StartsWith("size=", StringComparison.OrdinalIgnoreCase))
                    {
                        var now = DateTime.UtcNow;
                        if ((now - lastStatsLog).TotalSeconds < 2.0) return;
                        lastStatsLog = now;
                    }
                    Log(e.Data);
                };

                _activeCmdProcess = proc;
                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                proc.WaitForExit();
                exitCode = proc.ExitCode;
                _activeCmdProcess = null;
            }
            pipeErrorDetected = errFlag;
            return exitCode;
        }

        private int RunShellCommand(string command, string workingDir = null)
        {
            bool unused;
            return RunShellCommand(command, workingDir, out unused);
        }

        // ------------------------------------------------------------------
        //  Hashing (SHA-256) with *..\ prefix for SharpSFV.exe inside _Hash
        // ------------------------------------------------------------------

        private string Sha256OfFile(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.SequentialScan))
            {
                byte[] buf = new byte[1024 * 1024];
                int n;
                while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                {
                    if (_isAborted) return null;
                    sha.TransformBlock(buf, 0, n, null, 0);
                }
                sha.TransformFinalBlock(buf, 0, 0);
                return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            }
        }

        private bool WriteFilesManifest(string manifestPath)
        {
            try
            {
                var files = new DirectoryInfo(_gameDir)
                    .EnumerateFiles("*", SearchOption.AllDirectories)
                    .OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                long totalBytes = files.Sum(f => f.Length);
                long doneBytes = 0;
                int lastStep = -1;
                object sync = new object();
                var lines = new string[files.Count];
                int degree = Math.Max(1, Math.Min(4, Environment.ProcessorCount));

                Log(string.Format("[HASH] Hashing {0:N0} files ({1:F2} GB) with SHA-256...", files.Count, totalBytes / (1024.0 * 1024.0 * 1024.0)));

                Parallel.For(0, files.Count, new ParallelOptions { MaxDegreeOfParallelism = degree }, (i, state) =>
                {
                    if (_isAborted) { state.Stop(); return; }
                    var f = files[i];
                    string h = Sha256OfFile(f.FullName);
                    if (h == null) { state.Stop(); return; }

                    string rel = f.FullName.Substring(_gameDir.Length).TrimStart('\\', '/');
                    lines[i] = h + " *..\\" + rel;

                    long d = Interlocked.Add(ref doneBytes, f.Length);
                    int step = totalBytes > 0 ? (int)(d * 10 / totalBytes) : 10;
                    lock (sync)
                    {
                        if (step > lastStep)
                        {
                            lastStep = step;
                            Log(string.Format("[HASH] {0}%", Math.Min(100, step * 10)));
                        }
                    }
                });

                if (_isAborted || lines.Any(l => l == null)) return false;

                File.WriteAllLines(manifestPath, lines, new UTF8Encoding(true));
                Log("[HASH] Wrote " + HashFolderName + "\\" + Path.GetFileName(manifestPath));
                return true;
            }
            catch (AggregateException ae)
            {
                Log("[ERROR] Hashing failed: " + ae.Flatten().InnerExceptions.First().Message);
                return false;
            }
            catch (Exception ex)
            {
                Log("[ERROR] Hashing failed: " + ex.Message);
                return false;
            }
        }

        private bool WriteArchiveManifest(string outDir, string arcName, string manifestPath)
        {
            try
            {
                var parts = Directory.GetFiles(outDir, arcName + "*")
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                var lines = new List<string>();
                foreach (var part in parts)
                {
                    if (_isAborted) return false;
                    Log("[HASH] Archive part: " + Path.GetFileName(part));
                    string h = Sha256OfFile(part);
                    if (h == null) return false;
                    lines.Add(h + " *..\\" + Path.GetFileName(part));
                }
                if (lines.Count == 0) return false;
                File.WriteAllLines(manifestPath, lines, new UTF8Encoding(true));
                Log("[HASH] Wrote " + HashFolderName + "\\" + Path.GetFileName(manifestPath));
                return true;
            }
            catch (Exception ex)
            {
                Log("[ERROR] Archive hashing failed: " + ex.Message);
                return false;
            }
        }

        private void CopySharpSfvToHashDir(string hashDir)
        {
            if (File.Exists(_sharpSfvExe))
            {
                try
                {
                    File.Copy(_sharpSfvExe, Path.Combine(hashDir, "SharpSFV.exe"), true);
                    Log("[HASH] Copied SharpSFV.exe into " + HashFolderName + "\\");
                }
                catch (Exception ex)
                {
                    Log("[WARN] Could not copy SharpSFV.exe: " + ex.Message);
                }
            }
            else
            {
                Log("[WARN] SharpSFV.exe not found at: " + _sharpSfvExe);
            }
        }

        // ------------------------------------------------------------------
        //  Main Pipeline
        // ------------------------------------------------------------------

        private async void BtnStart_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_gameDir) || !Directory.Exists(_gameDir))
            {
                System.Windows.MessageBox.Show("Please select or drag & drop a valid game folder first.",
                    "Missing Input", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (string.IsNullOrEmpty(_outputBaseDir))
            {
                System.Windows.MessageBox.Show("Please select an Output Folder before starting the repack.",
                    "Missing Output Folder", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!Directory.Exists(_binDir))
            {
                System.Windows.MessageBox.Show("'Tools\\Compression\\Bin' folder not found!\n\nExpected: " + _binDir,
                    "Missing Tools", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            string arcBaseName = SanitizeArchiveBaseName(TxtArchiveName.Text);
            TxtArchiveName.Text = arcBaseName;
            string arcName = arcBaseName + ".bms";

            bool shrinkBink = ChkShrinkBink.IsChecked == true;
            bool shrinkFfmpeg = ChkShrinkFfmpeg.IsChecked == true;
            bool buildSetup = ChkBuildSetup.IsChecked == true;
            bool verifyArchive = ChkVerifyArchive.IsChecked == true;

            string preMode = RbPrePzlib.IsChecked == true ? "PZLIB" :
                             RbPreXtool.IsChecked == true ? "XTOOL" :
                             RbPreBoth.IsChecked == true ? "BOTH" : "NONE";

            string compMode = RbComp7za.IsChecked == true ? "7ZA" :
                              RbCompZstd.IsChecked == true ? "ZSTD" :
                              RbCompLizard.IsChecked == true ? "LIZARD" : "BROTLI";

            string tarExe = Path.Combine(_binDir, "tar.exe");
            string srepExe = Path.Combine(_binDir, "srep64.exe");
            string pzlibExe = Path.Combine(_binDir, "pzlib.exe");
            string xtoolExe = Path.Combine(_xtoolDir, "xtool.exe");

            string compDir = Path.Combine(_compRootDir,
                compMode == "7ZA" ? "7za" :
                compMode == "ZSTD" ? "zstd" :
                compMode == "LIZARD" ? "lizard" : "brotli");

            string compExe = Path.Combine(compDir,
                compMode == "7ZA" ? "7za.exe" :
                compMode == "ZSTD" ? "zstd.exe" :
                compMode == "LIZARD" ? "lizard.exe" : "brotli.exe");

            var missing = new List<string>();
            if (!File.Exists(tarExe)) missing.Add(tarExe);
            if (!File.Exists(srepExe)) missing.Add(srepExe);
            if ((preMode == "PZLIB" || preMode == "BOTH") && !File.Exists(pzlibExe)) missing.Add(pzlibExe);
            if ((preMode == "XTOOL" || preMode == "BOTH") && !File.Exists(xtoolExe)) missing.Add(xtoolExe);
            if (!File.Exists(compExe)) missing.Add(compExe);

            if (missing.Count > 0)
            {
                System.Windows.MessageBox.Show("Missing required tools:\n\n" + string.Join("\n", missing),
                    "Missing Tools", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (shrinkBink || shrinkFfmpeg)
            {
                var r = System.Windows.MessageBox.Show(
                    "Video shrinking will PERMANENTLY MODIFY video files inside:\n" + _gameDir +
                    "\n\nQuality will decrease slightly and cannot be restored to original.\nMake sure this is a copy! Continue?",
                    "Video Shrinking Warning", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (r != MessageBoxResult.Yes) return;
            }

            string srepCeil = ((ComboBoxItem)CmbSrepCeiling.SelectedItem).Tag.ToString();
            string srepBlock = ((ComboBoxItem)CmbSrepBlock.SelectedItem).Tag.ToString();
            string xtoolMem = ((ComboBoxItem)CmbXtoolMem.SelectedItem).Tag.ToString();
            string xtoolAlgo = ((ComboBoxItem)CmbXtoolAlgo.SelectedItem).Tag.ToString();

            string lvl7z = ((ComboBoxItem)Cmb7zaLevel.SelectedItem).Tag.ToString();
            string dict7z = ((ComboBoxItem)Cmb7zaDict.SelectedItem).Tag.ToString();
            string thr7z = ((ComboBoxItem)Cmb7zaThreads.SelectedItem).Tag.ToString();
            string split7z = ((ComboBoxItem)CmbSplitSize.SelectedItem).Tag.ToString();

            int zstdLvl = int.Parse(((ComboBoxItem)CmbZstdLevel.SelectedItem).Tag.ToString());
            string zstdWin = ((ComboBoxItem)CmbZstdWindow.SelectedItem).Tag.ToString();
            string zstdThr = ((ComboBoxItem)CmbZstdThreads.SelectedItem).Tag.ToString();

            string lizLvl = ((ComboBoxItem)CmbLizardLevel.SelectedItem).Tag.ToString();
            string lizBlk = ((ComboBoxItem)CmbLizardBlock.SelectedItem).Tag.ToString();
            bool lizBD = ChkLizardBD.IsChecked == true;

            string brLvl = ((ComboBoxItem)CmbBrotliLevel.SelectedItem).Tag.ToString();
            int brWin = int.Parse(((ComboBoxItem)CmbBrotliWindow.SelectedItem).Tag.ToString());

            string outDir = Path.Combine(_outputBaseDir, _gameName);
            string hashDir = Path.Combine(outDir, HashFolderName);
            try
            {
                Directory.CreateDirectory(outDir);
                Directory.CreateDirectory(hashDir);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("Could not create output folder:\n" + outDir + "\n\n" + ex.Message,
                    "Output Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            Log("[OUTPUT] Target directory: " + outDir);

            _isAborted = false;
            _isPaused = false;
            _isRunning = true;
            SetControlsEnabled(false);
            PbMain.IsIndeterminate = true;
            _startTime = DateTime.Now;
            _hwTimer.Start();

            bool success = false;

            await Task.Run(() =>
            {
                var tempCopiedOodleFiles = new List<string>();
                string activeOodleName = _detectedOodleDll;

                try
                {
                    // ---------- Stage 1: Video Shrinking ----------
                    if (shrinkBink || shrinkFfmpeg)
                    {
                        UpdateStatus("Stage 1/5: Shrinking Videos...");
                        RunVideoShrinking(shrinkBink, shrinkFfmpeg);
                        _gameSizeBytes = new DirectoryInfo(_gameDir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
                        Log(string.Format("[MEDIA] New Game Size after shrinking: {0:N0} bytes", _gameSizeBytes));
                    }
                    if (_isAborted) { UpdateStatus("Aborted"); return; }

                    // ---------- Stage 2: Hash all game files ----------
                    UpdateStatus("Stage 2/5: Hashing game files (SHA-256)...");
                    string filesManifest = Path.Combine(hashDir, FilesManifestName);
                    if (!WriteFilesManifest(filesManifest))
                    {
                        UpdateStatus(_isAborted ? "Aborted" : "Failed! hashing error (see log)");
                        return;
                    }
                    string filesManifestHash = Sha256OfFile(filesManifest);
                    CopySharpSfvToHashDir(hashDir);

                    // ---------- Oodle DLL setup for XTool ----------
                    if (preMode == "XTOOL" || preMode == "BOTH")
                    {
                        bool gameDllCopied = false;
                        if (!string.IsNullOrEmpty(_detectedOodleDll))
                        {
                            var srcDll = Directory.EnumerateFiles(_gameDir, _detectedOodleDll, SearchOption.AllDirectories).FirstOrDefault();
                            if (srcDll != null)
                            {
                                string dst = Path.Combine(_xtoolDir, _detectedOodleDll);
                                bool existed = File.Exists(dst);
                                File.Copy(srcDll, dst, true);
                                if (!existed) tempCopiedOodleFiles.Add(dst);
                                activeOodleName = _detectedOodleDll;
                                gameDllCopied = true;
                                Log("[XTOOL] Copied game Oodle DLL to Xtool folder: " + _detectedOodleDll);
                            }
                        }

                        // Fallback to oo2core_9_win64.dll ONLY if the game does not have its own Oodle DLL
                        if (!gameDllCopied && File.Exists(_xtoolOodleFallback))
                        {
                            string fallbackDst = Path.Combine(_xtoolDir, "oo2core_9_win64.dll");
                            if (!File.Exists(fallbackDst))
                            {
                                File.Copy(_xtoolOodleFallback, fallbackDst, true);
                                tempCopiedOodleFiles.Add(fallbackDst);
                            }
                            activeOodleName = "oo2core_9_win64.dll";
                            Log("[XTOOL] Game has no Oodle DLL - using fallback oo2core_9_win64.dll.");
                        }
                    }

                    // ---------- Stage 3: Compression Pipeline ----------
                    UpdateStatus("Stage 3/5: Running Compression Pipeline...");
                    string arcPath = Path.Combine(outDir, arcName);

                    foreach (var old in Directory.GetFiles(outDir, arcName + "*"))
                    {
                        try { File.Delete(old); Log("[CLEAN] Removed old output: " + Path.GetFileName(old)); } catch { }
                    }

                    string prePipe = "";
                    if (preMode == "PZLIB" || preMode == "BOTH")
                        prePipe += string.Format(" | \"{0}\" e -ct4 -st4 - -o -", pzlibExe);
                    if (preMode == "XTOOL" || preMode == "BOTH")
                    {
                        string xMemArg = string.IsNullOrEmpty(xtoolMem) ? "" : " " + xtoolMem;
                        prePipe += string.Format(" | (cd /d \"{0}\" && \"{1}\" precomp {2} -d1 -t4{3} - -)",
                            _xtoolDir, xtoolExe, xtoolAlgo, xMemArg);
                    }

                    string finalPipe;
                    string decompFlags = "";

                    if (compMode == "7ZA")
                    {
                        finalPipe = string.Format(" | \"{0}\" a -si -m0=lzma2 -mx={1} -md={2} -mmt={3} -t7z {4} \"{5}\"",
                            compExe, lvl7z, dict7z, thr7z, split7z, arcPath);
                    }
                    else if (compMode == "ZSTD")
                    {
                        string lvlArg = zstdLvl >= 20 ? "--ultra -" + zstdLvl : "-" + zstdLvl;
                        string winArg = "";
                        if (!string.IsNullOrEmpty(zstdWin))
                        {
                            winArg = " --long=" + zstdWin;
                            if (int.Parse(zstdWin) >= 28)
                                decompFlags = "--long=" + zstdWin;
                        }
                        finalPipe = string.Format(" | \"{0}\" {1}{2} {3} -f -o \"{4}\" -",
                            compExe, lvlArg, winArg, zstdThr, arcPath);
                    }
                    else if (compMode == "LIZARD")
                    {
                        string bdArg = lizBD ? " -BD" : "";
                        finalPipe = string.Format(" | \"{0}\" {1} {2}{3} -z -f - \"{4}\"",
                            compExe, lizLvl, lizBlk, bdArg, arcPath);
                    }
                    else
                    {
                        string winArg = brWin >= 25 ? "--large_window=" + brWin : "-w " + brWin;
                        if (brWin >= 25)
                            decompFlags = "--large_window=" + brWin;
                        finalPipe = string.Format(" | \"{0}\" -q {1} {2} -f -o \"{3}\" -",
                            compExe, brLvl, winArg, arcPath);
                    }

                    string fullCmd = string.Format("\"{0}\" -cf - -C \"{1}\" .{2} | \"{3}\" -m1f -a0 {4} {5} -mmap -pc - -{6}",
                        tarExe, _gameDir, prePipe, srepExe, srepBlock, srepCeil, finalPipe);

                    Log("[PIPE] Executing: " + fullCmd);
                    bool pipeError;
                    int code = RunShellCommand(fullCmd, _binDir, out pipeError);

                    if (_isAborted) { UpdateStatus("Aborted"); return; }

                    var produced = Directory.GetFiles(outDir, arcName + "*")
                        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                    long totalArcBytes = produced.Sum(f => new FileInfo(f).Length);
                    bool invalidTinyOutput = _gameSizeBytes > 65536 && totalArcBytes < 512;

                    if (code != 0 || pipeError || produced.Count == 0 || totalArcBytes <= 0 || invalidTinyOutput)
                    {
                        Log(string.Format("[ERROR] Pipeline failed! ExitCode={0}, PipeError={1}, Files={2}, OutputBytes={3}",
                            code, pipeError, produced.Count, totalArcBytes));
                        foreach (var bad in produced)
                        {
                            try { File.Delete(bad); } catch { }
                        }
                        UpdateStatus("Failed! check log.txt");
                        return;
                    }

                    // ---------- Stage 4: Hash Archive & Optional Integrity Test ----------
                    UpdateStatus("Stage 4/5: Hashing archive parts...");
                    string arcManifest = Path.Combine(hashDir, ArchiveManifestName);
                    if (!WriteArchiveManifest(outDir, arcName, arcManifest))
                    {
                        UpdateStatus(_isAborted ? "Aborted" : "Failed! archive hashing error");
                        return;
                    }
                    string arcManifestHash = Sha256OfFile(arcManifest);

                    if (verifyArchive)
                    {
                        UpdateStatus("Stage 4/5: Testing archive integrity...");
                        string targetArc = produced.First();
                        string testCmd;
                        if (compMode == "7ZA")
                            testCmd = string.Format("\"{0}\" t \"{1}\"", compExe, targetArc);
                        else if (compMode == "ZSTD")
                            testCmd = string.Format("\"{0}\" -t {1} \"{2}\"", compExe, decompFlags, targetArc);
                        else if (compMode == "LIZARD")
                            testCmd = string.Format("\"{0}\" -t \"{1}\"", compExe, targetArc);
                        else
                            testCmd = string.Format("\"{0}\" -t {1} \"{2}\"", compExe, decompFlags, targetArc);

                        Log("[TEST] Executing: " + testCmd);
                        int tcode = RunShellCommand(testCmd);
                        if (_isAborted) { UpdateStatus("Aborted"); return; }
                        if (tcode != 0)
                        {
                            Log("[ERROR] Archive integrity test FAILED (exit code " + tcode + ")");
                            UpdateStatus("Failed! archive test error");
                            return;
                        }
                        Log("[TEST] Archive integrity test passed.");
                    }

                    Log(string.Format("[DONE] Archive size: {0:N0} bytes ({1:F2} GB)", totalArcBytes, totalArcBytes / (1024.0 * 1024.0 * 1024.0)));

                    // ---------- Stage 5: Inno Setup Installer ----------
                    bool setupOk = true;
                    if (buildSetup)
                    {
                        UpdateStatus("Stage 5/5: Building Inno Setup Installer...");
                        PrepareCoverBmp();
                        setupOk = BuildInnoSetup(outDir, hashDir, arcName, preMode, compMode, compDir,
                                                 decompFlags, activeOodleName, filesManifestHash, arcManifestHash);
                    }

                    UpdateStatus(setupOk ? "COMPLETED SUCCESSFULLY!" : "Archive OK, but Setup build failed (see log)");
                    success = true;
                }
                catch (Exception ex)
                {
                    Log("[FATAL ERROR] " + ex.Message);
                    UpdateStatus("Failed!");
                }
                finally
                {
                    foreach (string tmpDll in tempCopiedOodleFiles)
                    {
                        try
                        {
                            if (File.Exists(tmpDll))
                                File.Delete(tmpDll);
                        }
                        catch { }
                    }
                }
            });

            _hwTimer.Stop();
            _isRunning = false;
            _isPaused = false;
            PbMain.IsIndeterminate = false;
            PbMain.Value = success ? 100 : 0;
            SetControlsEnabled(true);
        }

        private void SetControlsEnabled(bool idle)
        {
            BtnStart.IsEnabled = idle;
            BtnBrowseGame.IsEnabled = idle;
            BtnBrowseOutput.IsEnabled = idle;
            BtnBrowseCover.IsEnabled = idle;
            TxtArchiveName.IsEnabled = idle;
            BtnPause.IsEnabled = !idle;
            BtnPause.Content = "PAUSE";
            BtnCancel.IsEnabled = !idle;
        }

        // ------------------------------------------------------------------
        //  Video Shrinking (RadVideo64 for Bink, FFmpeg for safe video formats)
        // ------------------------------------------------------------------

        private void RecodeAndReplace(string command, string tmp, string original, string workingDir = null)
        {
            Log("[MEDIA] Executing: " + command);
            long origSize = new FileInfo(original).Length;
            int code = RunShellCommand(command, workingDir);
            bool ok = code == 0 && File.Exists(tmp) && new FileInfo(tmp).Length > 0;

            if (ok && new FileInfo(tmp).Length < origSize)
            {
                long newSize = new FileInfo(tmp).Length;
                File.Delete(original);
                File.Move(tmp, original);
                Log(string.Format("[MEDIA] Reduced {0}: {1:F2} MB -> {2:F2} MB",
                    Path.GetFileName(original), origSize / (1024.0 * 1024.0), newSize / (1024.0 * 1024.0)));
            }
            else
            {
                Log(ok ? "[MEDIA] Not smaller, original kept: " + Path.GetFileName(original)
                       : "[WARN] Recode failed, original kept: " + Path.GetFileName(original));
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        private void RunVideoShrinking(bool shrinkBink, bool shrinkFfmpeg)
        {
            if (shrinkBink)
            {
                if (File.Exists(_radVideoExe))
                {
                    var binkFiles = Directory.EnumerateFiles(_gameDir, "*.*", SearchOption.AllDirectories)
                        .Where(f => BinkVideoExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                        .ToList();

                    foreach (var file in binkFiles)
                    {
                        if (_isAborted) return;
                        Log("[RADVIDEO] Shrinking: " + Path.GetFileName(file));
                        string dir = Path.GetDirectoryName(file);
                        string nameNoExt = Path.GetFileNameWithoutExtension(file);
                        string ext = Path.GetExtension(file);
                        string tmp = Path.Combine(dir, nameNoExt + "_tmp" + ext);

                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }

                        string cmd = string.Format("\"{0}\" Bink \"{1}\" \"{2}\" /DataRateByPercent50 /O /#",
                            _radVideoExe, file, tmp);
                        RecodeAndReplace(cmd, tmp, file, Path.GetDirectoryName(_radVideoExe));
                    }
                }
                else
                {
                    Log("[WARN] radvideo64.exe not found at: " + _radVideoExe + " - Bink shrinking skipped.");
                }
            }

            if (shrinkFfmpeg)
            {
                if (File.Exists(_ffmpegExe))
                {
                    var vidFiles = Directory.EnumerateFiles(_gameDir, "*.*", SearchOption.AllDirectories)
                        .Where(f => FfmpegVideoExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                        .ToList();

                    foreach (var file in vidFiles)
                    {
                        if (_isAborted) return;
                        Log("[FFMPEG] Shrinking: " + Path.GetFileName(file));
                        string dir = Path.GetDirectoryName(file);
                        string nameNoExt = Path.GetFileNameWithoutExtension(file);
                        string ext = Path.GetExtension(file);
                        string tmp = Path.Combine(dir, nameNoExt + "_tmp" + ext);

                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }

                        bool isWebm = ext.Equals(".webm", StringComparison.OrdinalIgnoreCase);
                        string codecs = isWebm
                            ? "-c:v libvpx-vp9 -crf 33 -b:v 0 -c:a libopus -b:a 96k"
                            : "-c:v libx264 -crf 27 -preset fast -c:a aac -b:a 96k";

                        string cmd = string.Format("\"{0}\" -y -hide_banner -loglevel error -stats -i \"{1}\" {2} \"{3}\"",
                            _ffmpegExe, file, codecs, tmp);
                        RecodeAndReplace(cmd, tmp, file, Path.GetDirectoryName(_ffmpegExe));
                    }
                }
                else
                {
                    Log("[WARN] ffmpeg.exe not found at: " + _ffmpegExe + " - FFmpeg shrinking skipped.");
                }
            }
        }

        // ------------------------------------------------------------------
        //  Inno Setup
        // ------------------------------------------------------------------

        private void PrepareCoverBmp()
        {
            if (string.IsNullOrEmpty(_coverSourcePath) || !File.Exists(_coverSourcePath)) return;
            if (!Directory.Exists(_setupDir)) return;

            string destBmp = Path.Combine(_setupDir, "cover.bmp");
            using (Bitmap src = new Bitmap(_coverSourcePath))
            using (Bitmap bmp24 = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(bmp24))
                    g.DrawImage(src, 0, 0, src.Width, src.Height);
                bmp24.Save(destBmp, ImageFormat.Bmp);
            }
        }

        private bool BuildInnoSetup(string outDir, string hashDir, string arcName, string preMode,
                                    string compMode, string compDir, string decompFlags,
                                    string activeOodleName, string filesManifestHash, string arcManifestHash)
        {
            string iscc = Path.Combine(_setupDir, "ISCC.exe");
            string iss = Path.Combine(_setupDir, "SETUP.iss");

            if (!File.Exists(iscc))
            {
                Log("[SETUP] Not found: " + iscc);
                return false;
            }
            if (!File.Exists(iss))
            {
                Log("[SETUP] Not found: " + iss);
                return false;
            }

            var sb = new StringBuilder("/Q");
            Action<string, object> def = (k, v) => sb.AppendFormat(" \"/D{0}={1}\"", k, v);
            def("GameName", _gameName);
            def("GameSizeBytes", _gameSizeBytes);
            def("OodleDll", activeOodleName ?? "");
            def("PreMode", preMode);
            def("CompMode", compMode);
            def("DecompFlags", decompFlags ?? "");
            def("BinDir", _binDir);
            def("XtoolDir", _xtoolDir);
            def("CompDir", compDir);
            def("OutDir", outDir);
            def("HashDir", hashDir);
            def("ArcName", arcName);
            def("FilesManifestHash", filesManifestHash);
            def("ArcManifestHash", arcManifestHash);
            sb.AppendFormat(" \"{0}\"", iss);

            string cmdLine = string.Format("\"{0}\" {1}", iscc, sb);
            Log("[SETUP] Executing: " + cmdLine);
            int code = RunShellCommand(cmdLine);
            if (code != 0)
            {
                Log("[SETUP] ISCC failed with exit code " + code + ". Check SETUP.iss / log.");
                return false;
            }

            var found = new[] { outDir, _setupDir }
                .Where(Directory.Exists)
                .SelectMany(d => Directory.EnumerateFiles(d, "*.exe", SearchOption.AllDirectories))
                .Where(f => File.GetLastWriteTime(f) >= _startTime)
                .ToList();

            if (found.Count == 0)
            {
                Log("[SETUP] ISCC succeeded but no new .exe was found.");
                return false;
            }

            foreach (var f in found) Log("[SETUP] Installer created: " + f);
            return true;
        }

        // ------------------------------------------------------------------
        //  Pause / Cancel
        // ------------------------------------------------------------------

        private void BtnPause_Click(object sender, RoutedEventArgs e)
        {
            _isPaused = !_isPaused;
            foreach (var p in OurProcesses(ToolProcessNames))
            {
                try
                {
                    if (_isPaused) NtSuspendProcess(p.Handle);
                    else NtResumeProcess(p.Handle);
                }
                catch { }
                finally { p.Dispose(); }
            }
            BtnPause.Content = _isPaused ? "RESUME" : "PAUSE";
            UpdateStatus(_isPaused ? "PAUSED (RAM Preserved)" : "Resumed...");
            Log(_isPaused ? "[SYSTEM] Pipeline PAUSED." : "[SYSTEM] Pipeline RESUMED.");
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            _isAborted = true;

            var cmd = _activeCmdProcess;
            if (cmd != null)
            {
                try
                {
                    Process.Start(new ProcessStartInfo("taskkill", "/PID " + cmd.Id + " /T /F")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
                catch { }
            }

            foreach (var p in OurProcesses(ToolProcessNames))
            {
                try { p.Kill(); }
                catch { }
                finally { p.Dispose(); }
            }

            _isPaused = false;
            BtnPause.Content = "PAUSE";
            Log("[ABORT] Process killed by user.");
        }
    }
}