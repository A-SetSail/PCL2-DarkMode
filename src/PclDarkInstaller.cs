using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("PCL2深色模式")]
[assembly: AssemblyProduct("PCL2深色模式")]
[assembly: AssemblyDescription("为官方原版 PCL2 添加深色模式（自动适配版本）")]
[assembly: AssemblyCompany("PCL Dark Mode Patch")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace PclDarkInstaller
{
    internal enum PatchState
    {
        NotFound,
        Unsupported,
        Original,
        Other,
        Patched
    }

    internal sealed class OperationResult
    {
        public int Code;
        public string Message;
        public OperationResult(int code, string message)
        {
            Code = code;
            Message = message;
        }
    }

    internal sealed class PatchCore
    {
        public const string OriginalHash2991 = "5F9015B4CC59BCEFBBFF4CA4AEE4ABBBCA0AFBD40960FF1A8E37B1A985DF0CE2";
        public const string OriginalHash2992 = "8799C6F7DCFD09F02F3F9C74BCDA03740210248798702094BCA4C08BBFD8F985";
        private const string ToolVersion = "1.0.0";

        public readonly string BaseDir;
        public string TargetExe { get; private set; }
        public PatchState State { get; private set; }
        public string StateText { get; private set; }

        private readonly byte[] _patcherBytes;
        private readonly byte[] _dnlibBytes;
        private readonly byte[] _helperBytes;

        private string DarkModeDir { get { return Path.Combine(BaseDir, "PCL", "DarkMode"); } }
        private string BackupDir { get { return Path.Combine(DarkModeDir, "backup"); } }
        private string BackupFile { get { return Path.Combine(BackupDir, "Plain Craft Launcher 2.exe"); } }
        private string LogFile { get { return Path.Combine(DarkModeDir, "install.log"); } }
        private string ToolsDir { get { return Path.Combine(DarkModeDir, "tools"); } }
        private string PatcherPath { get { return Path.Combine(ToolsDir, "PclPatcher.exe"); } }
        private string DnlibPath { get { return Path.Combine(ToolsDir, "dnlib.dll"); } }
        private string HelperPath { get { return Path.Combine(ToolsDir, "PclDarkPatch.dll"); } }

        public PatchCore()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            if (dir.Length > 3) dir = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            BaseDir = dir;
            _patcherBytes = ReadResource("PatcherExe");
            _dnlibBytes = ReadResource("DnlibDll");
            _helperBytes = ReadResource("HelperDll");
        }

        private static byte[] ReadResource(string name)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (stream == null) throw new Exception("工具内部缺少资源：" + name);
                using (var memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    return memory.ToArray();
                }
            }
        }

        public static string ComputeSha256(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                var builder = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) builder.Append(b.ToString("X2"));
                return builder.ToString();
            }
        }

        public static string ComputeSha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                var builder = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) builder.Append(b.ToString("X2"));
                return builder.ToString();
            }
        }

        private static bool ContainsBytes(byte[] data, byte[] pattern)
        {
            if (data == null || pattern == null || pattern.Length == 0) return false;
            int last = data.Length - pattern.Length;
            for (int i = 0; i <= last; i++)
            {
                if (data[i] != pattern[0]) continue;
                bool ok = true;
                for (int j = 1; j < pattern.Length; j++)
                {
                    if (data[i + j] != pattern[j]) { ok = false; break; }
                }
                if (ok) return true;
            }
            return false;
        }

        private static bool IsDarkPatched(string path)
        {
            try
            {
                byte[] data = File.ReadAllBytes(path);
                // "PclDarkPatch" is added as an embedded resource key (ASCII metadata).
                // "ColorBrushPillText" is an IL string literal, stored in the #US heap as UTF-16.
                return ContainsBytes(data, Encoding.ASCII.GetBytes("PclDarkPatch")) &&
                       ContainsBytes(data, Encoding.Unicode.GetBytes("ColorBrushPillText"));
            }
            catch
            {
                return false;
            }
        }

        private static string GetFileVersion(string path)
        {
            try
            {
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
                if (!string.IsNullOrEmpty(info.FileVersion)) return info.FileVersion.Trim();
                if (!string.IsNullOrEmpty(info.ProductVersion)) return info.ProductVersion.Trim();
            }
            catch { }
            return "未知版本";
        }

        public void Refresh()
        {
            if (TargetExe == null || !File.Exists(TargetExe))
            {
                TargetExe = FindTargetExe();
            }
            if (TargetExe == null || !File.Exists(TargetExe))
            {
                State = PatchState.NotFound;
                StateText = "未找到 PCL2 启动器（请把本程序放在 Plain Craft Launcher 2.exe 同一文件夹）";
                return;
            }
            string hash;
            try
            {
                hash = ComputeSha256(TargetExe);
            }
            catch
            {
                State = PatchState.Unsupported;
                StateText = "无法读取 PCL2 文件";
                return;
            }
            string version = GetFileVersion(TargetExe);
            if (IsDarkPatched(TargetExe))
            {
                State = PatchState.Patched;
                StateText = "已安装深色模式（单文件自包含版本，PCL " + version + "）";
                return;
            }
            string backupHash = null;
            try { if (File.Exists(BackupFile)) backupHash = ComputeSha256(BackupFile); } catch { }
            if (backupHash != null && backupHash == hash)
            {
                State = PatchState.Original;
                StateText = "未安装深色模式（当前文件与备份一致，版本 " + version + "）";
                return;
            }
            if (hash == OriginalHash2991 || hash == OriginalHash2992)
            {
                State = PatchState.Original;
                StateText = "官方原版 PCL " + version + "，尚未安装深色模式";
                return;
            }
            State = PatchState.Other;
            StateText = "检测到 PCL " + version + "（安装时将自动适配），尚未安装深色模式";
        }

        private string FindTargetExe()
        {
            string exact = Path.Combine(BaseDir, "Plain Craft Launcher 2.exe");
            if (File.Exists(exact)) return exact;

            string selfPath = null;
            try { selfPath = Process.GetCurrentProcess().MainModule.FileName; } catch { }
            string[] files;
            try { files = Directory.GetFiles(BaseDir, "*.exe"); }
            catch { return null; }
            foreach (string file in files)
            {
                if (selfPath != null && String.Equals(file, selfPath, StringComparison.OrdinalIgnoreCase)) continue;
                if (Path.GetFileName(file).Equals("PclPatcher.exe", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    FileVersionInfo info = FileVersionInfo.GetVersionInfo(file);
                    string product = info.ProductName ?? "";
                    if (product.IndexOf("Plain Craft Launcher", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        product.IndexOf("Community", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        return file;
                    }
                }
                catch { }
            }
            return null;
        }

        private string FindBackup()
        {
            try { if (File.Exists(BackupFile)) return BackupFile; } catch { }
            string[] candidates = new string[]
            {
                Path.Combine(BaseDir, "Plain Craft Launcher 2.exe.bak"),
                Path.Combine(BaseDir, "Plain Craft Launcher 2.exe.orig"),
                Path.Combine(BaseDir, "Plain Craft Launcher 2.exe.original")
            };
            foreach (string candidate in candidates)
            {
                try { if (File.Exists(candidate)) return candidate; } catch { }
            }
            return null;
        }

        public bool CanRestore()
        {
            try
            {
                string backup = FindBackup();
                if (backup == null || TargetExe == null || !File.Exists(TargetExe)) return false;
                return ComputeSha256(backup) != ComputeSha256(TargetExe);
            }
            catch { return false; }
        }

        private void EnsureDataDir()
        {
            Directory.CreateDirectory(BackupDir);
            try
            {
                FileAttributes attrs = File.GetAttributes(DarkModeDir);
                if ((attrs & FileAttributes.Hidden) == 0)
                {
                    File.SetAttributes(DarkModeDir, attrs | FileAttributes.Hidden);
                }
            }
            catch { }
        }

        private void EnsureTools()
        {
            Directory.CreateDirectory(ToolsDir);
            File.WriteAllBytes(PatcherPath, _patcherBytes);
            File.WriteAllBytes(DnlibPath, _dnlibBytes);
            File.WriteAllBytes(HelperPath, _helperBytes);
        }

        private void Log(string message)
        {
            try
            {
                EnsureDataDir();
                File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + message + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }

        private bool IsTargetRunning()
        {
            if (TargetExe == null) return false;
            string processName = Path.GetFileNameWithoutExtension(TargetExe);
            try
            {
                foreach (Process process in Process.GetProcessesByName(processName))
                {
                    try
                    {
                        if (String.Equals(process.MainModule.FileName, TargetExe, StringComparison.OrdinalIgnoreCase)) return true;
                    }
                    catch { }
                }
            }
            catch { }
            try
            {
                using (new FileStream(TargetExe, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { }
            return false;
        }

        private void MoveLegacyFile(string path, string legacyName)
        {
            try
            {
                if (!File.Exists(path)) return;
                string legacyDir = Path.Combine(DarkModeDir, "legacy");
                Directory.CreateDirectory(legacyDir);
                string dest = Path.Combine(legacyDir, legacyName);
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(path, dest);
            }
            catch { }
        }

        private void CleanupLegacySidecar()
        {
            MoveLegacyFile(Path.Combine(BaseDir, "PclDarkPatch.dll"), "PclDarkPatch.dll");
            MoveLegacyFile(Path.Combine(BaseDir, "PclDarkPatch.log"), "PclDarkPatch.log");
        }

        private void WriteManifest(string originalHash, string patchedHash, bool restored)
        {
            try
            {
                string manifest = "tool_version=" + ToolVersion + Environment.NewLine +
                    "time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine +
                    "pcl_version=" + GetFileVersion(TargetExe) + Environment.NewLine +
                    "status=" + (restored ? "restored" : "installed") + Environment.NewLine +
                    "original_sha256=" + (originalHash ?? "") + Environment.NewLine +
                    "patched_sha256=" + (patchedHash ?? "") + Environment.NewLine +
                    "backup=backup\\Plain Craft Launcher 2.exe" + Environment.NewLine;
                File.WriteAllText(Path.Combine(DarkModeDir, "manifest.txt"), manifest, new UTF8Encoding(false));
            }
            catch { }
        }

        private static string Quote(string value)
        {
            return "\"" + value + "\"";
        }

        private bool RunDynamicPatch(string target, string tempFile, out string stderrText, out int exitCode)
        {
            stderrText = "";
            exitCode = -1;
            try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            ProcessStartInfo info = new ProcessStartInfo();
            info.FileName = PatcherPath;
            info.Arguments = Quote(target) + " " + Quote(HelperPath) + " " + Quote(tempFile);
            info.WorkingDirectory = ToolsDir;
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            using (Process process = new Process())
            {
                process.StartInfo = info;
                process.Start();
                var outTask = process.StandardOutput.ReadToEndAsync();
                var errTask = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(120000))
                {
                    try { process.Kill(); } catch { }
                    stderrText = "自动适配超时";
                    return false;
                }
                string outText = outTask.Result;
                stderrText = errTask.Result;
                exitCode = process.ExitCode;
                Log("patcher exit=" + exitCode + " stdout=" + outText.Replace("\r", " ").Replace("\n", " | ").Trim());
                if (!string.IsNullOrEmpty(stderrText)) Log("patcher stderr=" + stderrText.Replace("\r", " ").Replace("\n", " | ").Trim());
            }
            return exitCode == 0 && File.Exists(tempFile);
        }

        private static OperationResult Fail(int code, string message)
        {
            return new OperationResult(code, message);
        }

        private static OperationResult Ok(int code, string message)
        {
            return new OperationResult(code, message);
        }

        public OperationResult Install()
        {
            Refresh();
            Log("Install start: state=" + State + " target=" + TargetExe);
            if (State == PatchState.NotFound) return Fail(2, "未找到 PCL2 启动器。\n请把本程序放到包含 Plain Craft Launcher 2.exe 的文件夹中再运行。");
            if (State == PatchState.Patched) return Ok(0, "深色模式已经安装，无需重复操作。");
            bool running = IsTargetRunning();
            Log("Install: running=" + running);
            if (running) return Fail(4, "PCL 正在运行，请先关闭 PCL 后再安装。");

            try
            {
                EnsureDataDir();
                EnsureTools();
                Log("Install: tools ready");

                string preHash = ComputeSha256(TargetExe);
                File.Copy(TargetExe, BackupFile, true);
                Log("Install: backup saved " + preHash);

                string tempFile = TargetExe + ".darkmode.tmp";
                string stderr;
                int exitCode;
                bool ok = RunDynamicPatch(TargetExe, tempFile, out stderr, out exitCode);
                if (!ok)
                {
                    try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
                    string detail = (stderr ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                    if (detail.Length > 260) detail = detail.Substring(0, 260) + "...";
                    Log("Install: adaptation failed: " + detail);
                    return Fail(3, "自动适配失败：当前 PCL 文件结构可能不同，或已被其他方式修改。\n未改动原程序。\n" + detail);
                }
                if (!IsDarkPatched(tempFile))
                {
                    try { File.Delete(tempFile); } catch { }
                    throw new Exception("生成的补丁文件未通过校验。");
                }
                try
                {
                    File.Replace(tempFile, TargetExe, null, true);
                }
                catch (Exception replaceEx)
                {
                    Log("Install: File.Replace failed, fallback: " + replaceEx.Message);
                    File.Copy(tempFile, TargetExe, true);
                    try { File.Delete(tempFile); } catch { }
                }
                if (!IsDarkPatched(TargetExe))
                {
                    try { File.Copy(BackupFile, TargetExe, true); } catch { }
                    throw new Exception("写入后校验失败，已尝试恢复备份。");
                }
                string postHash = ComputeSha256(TargetExe);
                CleanupLegacySidecar();
                WriteManifest(preHash, postHash, false);
                Refresh();
                Log("安装成功（tool " + ToolVersion + "）");
                return Ok(0, "深色模式安装成功！（PCL " + GetFileVersion(TargetExe) + "）\n\n现在可以启动 PCL 了。\n原始文件已备份到 PCL\\DarkMode\\backup（隐藏文件夹）。");
            }
            catch (Exception ex)
            {
                Log("安装失败: " + ex);
                return Fail(6, "安装失败：" + ex.Message);
            }
        }

        public OperationResult Restore()
        {
            Refresh();
            if (TargetExe == null || !File.Exists(TargetExe)) return Fail(2, "未找到 PCL2 启动器。");
            string backup = FindBackup();
            if (backup == null) return Fail(5, "找不到备份文件（PCL\\DarkMode\\backup）。");
            string backupHash;
            string targetHash;
            try
            {
                backupHash = ComputeSha256(backup);
                targetHash = ComputeSha256(TargetExe);
            }
            catch (Exception ex)
            {
                return Fail(6, "校验失败：" + ex.Message);
            }
            if (targetHash == backupHash) return Ok(0, "当前文件已经和备份一致，无需恢复。");
            if (IsTargetRunning()) return Fail(4, "PCL 正在运行，请先关闭 PCL 后再恢复。");

            try
            {
                EnsureDataDir();
                if (!String.Equals(backup, BackupFile, StringComparison.OrdinalIgnoreCase))
                {
                    Directory.CreateDirectory(BackupDir);
                    File.Copy(backup, BackupFile, true);
                }
                string tempFile = TargetExe + ".restore.tmp";
                File.Copy(BackupFile, tempFile, true);
                try
                {
                    File.Replace(tempFile, TargetExe, null, true);
                }
                catch
                {
                    File.Copy(tempFile, TargetExe, true);
                    try { File.Delete(tempFile); } catch { }
                }
                if (ComputeSha256(TargetExe) != backupHash) throw new Exception("恢复后校验失败。");
                Refresh();
                WriteManifest(backupHash, "", true);
                Log("恢复备份成功");
                return Ok(0, "已恢复为安装前的版本。\n可以重新启动 PCL 了。");
            }
            catch (Exception ex)
            {
                Log("恢复失败: " + ex);
                return Fail(6, "恢复失败：" + ex.Message);
            }
        }

        public bool Launch()
        {
            try
            {
                if (TargetExe == null || !File.Exists(TargetExe)) return false;
                Process.Start(new ProcessStartInfo(TargetExe) { WorkingDirectory = BaseDir, UseShellExecute = true });
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
    internal sealed class MainForm : Form
    {
        private readonly PatchCore _core;
        private Label _lblPath;
        private Label _lblState;
        private Label _lblStatus;
        private Button _btnInstall;
        private Button _btnRestore;
        private Button _btnLaunch;
        private Button _btnClose;

        public MainForm(PatchCore core)
        {
            _core = core;
            BuildUi();
            RefreshUi();
        }

        private void BuildUi()
        {
            Text = "PCL2深色模式";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = true;
            ClientSize = new Size(620, 360);
            BackColor = Color.FromArgb(30, 32, 36);
            ForeColor = Color.FromArgb(230, 232, 237);
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null) Icon = icon;
            }
            catch { }

            var lblTitle = new Label();
            lblTitle.Text = "PCL2深色模式";
            lblTitle.Font = new Font("Microsoft YaHei UI", 17F, FontStyle.Bold, GraphicsUnit.Point);
            lblTitle.ForeColor = Color.White;
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(24, 18);
            Controls.Add(lblTitle);

            var lblSub = new Label();
            lblSub.Text = "官方原版 PCL2 · 单文件安装工具 v1.0 · 本程序由 AI 辅助完成";
            lblSub.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            lblSub.ForeColor = Color.FromArgb(160, 166, 176);
            lblSub.AutoSize = true;
            lblSub.Location = new Point(26, 56);
            Controls.Add(lblSub);

            var card = new Panel();
            card.BackColor = Color.FromArgb(37, 40, 46);
            card.Location = new Point(24, 92);
            card.Size = new Size(572, 150);
            Controls.Add(card);

            var lblPathTitle = new Label();
            lblPathTitle.Text = "PCL 启动器";
            lblPathTitle.ForeColor = Color.FromArgb(150, 156, 166);
            lblPathTitle.AutoSize = true;
            lblPathTitle.Location = new Point(16, 13);
            card.Controls.Add(lblPathTitle);

            _lblPath = new Label();
            _lblPath.Text = "";
            _lblPath.ForeColor = Color.FromArgb(232, 234, 238);
            _lblPath.AutoSize = false;
            _lblPath.AutoEllipsis = true;
            _lblPath.Location = new Point(16, 33);
            _lblPath.Size = new Size(540, 24);
            card.Controls.Add(_lblPath);

            var lblStateTitle = new Label();
            lblStateTitle.Text = "当前状态";
            lblStateTitle.ForeColor = Color.FromArgb(150, 156, 166);
            lblStateTitle.AutoSize = true;
            lblStateTitle.Location = new Point(16, 66);
            card.Controls.Add(lblStateTitle);

            _lblState = new Label();
            _lblState.Text = "";
            _lblState.Font = new Font("Microsoft YaHei UI", 10.5F, FontStyle.Bold, GraphicsUnit.Point);
            _lblState.AutoSize = false;
            _lblState.AutoEllipsis = true;
            _lblState.Location = new Point(16, 86);
            _lblState.Size = new Size(540, 26);
            card.Controls.Add(_lblState);

            var lblNote = new Label();
            lblNote.Text = "原始文件备份与安装记录保存在 PCL\\DarkMode（隐藏文件夹）中，同一目录只保留本工具。";
            lblNote.ForeColor = Color.FromArgb(132, 138, 148);
            lblNote.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
            lblNote.AutoSize = true;
            lblNote.Location = new Point(16, 118);
            card.Controls.Add(lblNote);

            _btnInstall = MakeButton("安装深色模式", new Point(24, 260), new Size(212, 42), true);
            _btnInstall.Click += OnInstallClick;
            Controls.Add(_btnInstall);

            _btnRestore = MakeButton("恢复备份", new Point(248, 260), new Size(132, 42), false);
            _btnRestore.Click += OnRestoreClick;
            Controls.Add(_btnRestore);

            _btnLaunch = MakeButton("启动 PCL", new Point(392, 260), new Size(120, 42), false);
            _btnLaunch.Click += OnLaunchClick;
            Controls.Add(_btnLaunch);

            _btnClose = MakeButton("关闭", new Point(524, 260), new Size(72, 42), false);
            _btnClose.Click += delegate { Close(); };
            Controls.Add(_btnClose);

            _lblStatus = new Label();
            _lblStatus.Text = "就绪";
            _lblStatus.ForeColor = Color.FromArgb(160, 166, 176);
            _lblStatus.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
            _lblStatus.AutoSize = false;
            _lblStatus.AutoEllipsis = true;
            _lblStatus.Location = new Point(26, 318);
            _lblStatus.Size = new Size(570, 28);
            Controls.Add(_lblStatus);
        }

        private static Button MakeButton(string text, Point location, Size size, bool primary)
        {
            var button = new Button();
            button.Text = text;
            button.Location = location;
            button.Size = size;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
            button.Cursor = Cursors.Hand;
            button.UseVisualStyleBackColor = false;
            if (primary)
            {
                button.BackColor = Color.FromArgb(52, 124, 235);
                button.ForeColor = Color.White;
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(70, 142, 250);
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(40, 104, 210);
            }
            else
            {
                button.BackColor = Color.FromArgb(54, 58, 66);
                button.ForeColor = Color.FromArgb(232, 234, 238);
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(70, 75, 85);
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(44, 48, 56);
            }
            return button;
        }

        private void RefreshUi()
        {
            _core.Refresh();
            _lblPath.Text = _core.TargetExe == null ? "未找到 PCL2 启动器（Plain Craft Launcher 2.exe）" : _core.TargetExe;
            _lblState.Text = _core.StateText;

            if (_core.State == PatchState.Patched) _lblState.ForeColor = Color.FromArgb(86, 200, 140);
            else if (_core.State == PatchState.Original) _lblState.ForeColor = Color.FromArgb(232, 190, 92);
            else if (_core.State == PatchState.Other) _lblState.ForeColor = Color.FromArgb(232, 190, 92);
            else _lblState.ForeColor = Color.FromArgb(255, 110, 110);

            if (_core.State == PatchState.Original || _core.State == PatchState.Other)
            {
                _btnInstall.Text = "安装深色模式";
                _btnInstall.Enabled = true;
            }
            else if (_core.State == PatchState.Patched)
            {
                _btnInstall.Text = "深色模式已安装";
                _btnInstall.Enabled = false;
            }
            else
            {
                _btnInstall.Text = "安装深色模式";
                _btnInstall.Enabled = false;
            }

            _btnRestore.Enabled = _core.CanRestore();
            _btnLaunch.Enabled = _core.TargetExe != null && File.Exists(_core.TargetExe);
        }

        private void OnInstallClick(object sender, EventArgs e)
        {
            _lblStatus.Text = "正在安装深色补丁...";
            _lblStatus.Update();
            OperationResult result = _core.Install();
            RefreshUi();
            _lblStatus.Text = result.Message.Replace("\r", " ").Replace("\n", " ");
            if (result.Code == 0) MessageBox.Show(this, result.Message, "PCL2深色模式", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else MessageBox.Show(this, result.Message, "PCL2深色模式", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void OnRestoreClick(object sender, EventArgs e)
        {
            if (MessageBox.Show(this, "确定要把 PCL 恢复为安装前的备份版本吗？", "恢复备份", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _lblStatus.Text = "正在恢复备份...";
            _lblStatus.Update();
            OperationResult result = _core.Restore();
            RefreshUi();
            _lblStatus.Text = result.Message.Replace("\r", " ").Replace("\n", " ");
            if (result.Code == 0) MessageBox.Show(this, result.Message, "恢复备份", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else MessageBox.Show(this, result.Message, "恢复备份", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void OnLaunchClick(object sender, EventArgs e)
        {
            if (!_core.Launch()) MessageBox.Show(this, "启动 PCL 失败，请检查 PCL 文件是否存在。", "PCL2深色模式", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else Close();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            PatchCore core = new PatchCore();
            core.Refresh();

            if (args != null && args.Length > 0)
            {
                string command = args[0].ToLowerInvariant();
                if (command == "--install" || command == "/install")
                {
                    return core.Install().Code;
                }
                if (command == "--restore" || command == "/restore")
                {
                    return core.Restore().Code;
                }
                if (command == "--status" || command == "/status")
                {
                    try
                    {
                        string dir = Path.Combine(core.BaseDir, "PCL", "DarkMode");
                        Directory.CreateDirectory(dir);
                        File.WriteAllText(Path.Combine(dir, "status.txt"), core.State.ToString(), new UTF8Encoding(false));
                    }
                    catch { }
                    return 0;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(core));
            return 0;
        }
    }
}