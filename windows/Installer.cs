using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class Installer : Form {
    readonly TextBox folder = new TextBox { Dock = DockStyle.Fill };
    readonly CheckBox desktop = new CheckBox { Text = "바탕 화면에 바로가기 만들기", Checked = true, AutoSize = true };
    readonly CheckBox startup = new CheckBox { Text = "Windows 로그인 시 앱 열기 (화면 연결은 수동 시작)", AutoSize = true };
    readonly Label state = new Label { Text = "설치 위치를 확인한 뒤 설치 / 업데이트를 누르세요.", AutoSize = true };
    readonly ProgressBar progress = new ProgressBar { Dock = DockStyle.Fill, Height = 8, Visible = false };
    readonly Button install = new Button { Text = "설치 / 업데이트", AutoSize = true, Padding = new Padding(18, 9, 18, 9) };
    readonly Button open = new Button { Text = "앱 열기", AutoSize = true, Padding = new Padding(18, 9, 18, 9), Visible = false };
    readonly Button browse = new Button { Text = "폴더 선택", AutoSize = true };
    bool busy;
    Installer() {
        Text = "RP6 ScreenPad 설치"; Font = new Font("맑은 고딕", 10);
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(740, 500); MinimumSize = new Size(700, 510);
        BackColor = Color.FromArgb(244, 247, 251); ForeColor = Color.FromArgb(25, 35, 55);
        StartPosition = FormStartPosition.CenterScreen; MaximizeBox = false;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(32), AutoScroll = true };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label { Text = "RP6 SCREENPAD", AutoSize = true, Font = new Font("맑은 고딕", 24, FontStyle.Bold) });
        layout.Controls.Add(new Label { Text = "설치 / 업데이트    ·    v" + DesktopIntegration.Version, AutoSize = true, ForeColor = Color.FromArgb(35, 99, 235), Margin = new Padding(0, 4, 0, 20) });
        layout.Controls.Add(new Label { Text = "RP6를 USB 확장 화면과 게임패드로 사용하세요.\n설치 후 앱에서 시작을 눌러야 화면 연결이 켜집니다.", AutoSize = true, Margin = new Padding(0, 0, 0, 18) });
        layout.Controls.Add(new Label { Text = "설치 위치 · 업데이트할 때는 기존 폴더를 선택하세요", AutoSize = true });
        var pathRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 6, 0, 14) };
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        try { folder.Text = DesktopIntegration.DefaultInstallDirectory(); }
        catch { folder.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "RP6ScreenPad"); }
        pathRow.Controls.Add(folder); pathRow.Controls.Add(browse); layout.Controls.Add(pathRow);
        startup.Checked = File.Exists(DesktopIntegration.StartupLink);
        layout.Controls.Add(desktop); layout.Controls.Add(startup);
        layout.Controls.Add(new Label { Text = "업데이트 시 해당 폴더의 실행 중인 앱을 종료합니다.\n드라이버와 영상 도구는 설치 후 앱의 ‘필수 구성 요소 설치’에서 받습니다.", AutoSize = true, ForeColor = Color.FromArgb(95, 110, 130), Margin = new Padding(0, 12, 0, 12) });
        layout.Controls.Add(state); layout.Controls.Add(progress);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 15, 0, 0) };
        install.FlatStyle = FlatStyle.Flat; install.BackColor = Color.FromArgb(35, 99, 235); install.ForeColor = Color.White;
        actions.Controls.Add(install); actions.Controls.Add(open); layout.Controls.Add(actions); Controls.Add(layout);
        browse.Click += delegate { using (var dialog = new FolderBrowserDialog { SelectedPath = folder.Text, Description = "설치하거나 업데이트할 폴더를 선택하세요." }) { if (dialog.ShowDialog(this) == DialogResult.OK) folder.Text = dialog.SelectedPath; } };
        install.Click += async delegate { await Install(); };
        open.Click += delegate { try { Process.Start(new ProcessStartInfo(Path.Combine(folder.Text, "RP6ScreenPad.exe")) { UseShellExecute = true }); Close(); } catch (Exception e) { MessageBox.Show(this, e.Message, Text); } };
        FormClosing += delegate(object s, FormClosingEventArgs e) { if (busy) { e.Cancel = true; state.Text = "설치가 끝날 때까지 기다려주세요."; } };
    }

    async Task Install() {
        if (busy) return;
        string destination;
        try {
            destination = Path.GetFullPath(folder.Text.Trim());
            if (String.Equals(destination.TrimEnd('\\'), Path.GetPathRoot(destination).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) throw new IOException("드라이브 루트 대신 앱 전용 폴더를 선택하세요.");
        } catch (Exception e) { MessageBox.Show(this, e.Message, Text); return; }
        busy = true; install.Enabled = browse.Enabled = folder.Enabled = desktop.Enabled = startup.Enabled = false; open.Visible = false;
        progress.Visible = true; progress.Style = ProgressBarStyle.Marquee; state.Text = "앱을 정리하고 파일을 설치하고 있습니다…";
        try {
            await Task.Run(delegate {
                StopInstalledApps(destination);
                using (var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip")) InstallFiles(payload, destination);
            });
            string exe = Path.Combine(destination, "RP6ScreenPad.exe");
            DesktopIntegration.Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "RP6 ScreenPad.lnk"), exe);
            if (desktop.Checked) DesktopIntegration.Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "RP6 ScreenPad.lnk"), exe);
            DesktopIntegration.SetStartup(startup.Checked, exe);
            DesktopIntegration.RememberInstallDirectory(destination);
            folder.Text = destination; state.Text = "설치 완료! 앱을 열고 연결 준비에서 설치 상태를 확인하세요.";
            open.Visible = true; install.Text = "다시 설치";
        } catch (Exception e) { state.Text = "설치하지 못했습니다. 오류를 확인하고 다시 시도하세요."; MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        finally { busy = false; install.Enabled = browse.Enabled = folder.Enabled = desktop.Enabled = startup.Enabled = true; progress.Visible = false; }
    }

    static void StopInstalledApps(string destination) {
        foreach (string name in new[] { "RP6ScreenPad", "RP6Pad", "RP6Minimap" }) {
            foreach (var process in Process.GetProcessesByName(name)) using (process) {
                string path;
                try { path = process.MainModule.FileName; } catch (System.ComponentModel.Win32Exception) { continue; }
                if (!String.Equals(Path.GetDirectoryName(path), destination.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
                if (name == "RP6Pad") {
                    using (var stop = Process.Start(new ProcessStartInfo(path, "--screen stop") { UseShellExecute = false, CreateNoWindow = true })) stop.WaitForExit(5000);
                } else process.CloseMainWindow();
                if (!process.WaitForExit(25000)) throw new IOException(name + " 앱을 닫은 뒤 다시 설치해주세요.");
            }
        }
    }

    // Update only packaged files. Preserve FFmpeg, logs, settings and other user files.
    // Back up every existing target before writing; restore on a partial copy failure.
    internal static void InstallFiles(Stream payload, string destination) {
        if (payload == null) throw new IOException("설치 데이터가 없습니다.");
        string temp = Path.Combine(Path.GetTempPath(), "RP6-install-" + Guid.NewGuid().ToString("N"));
        string staged = Path.Combine(temp, "new"), backup = Path.Combine(temp, "old");
        Directory.CreateDirectory(staged); Directory.CreateDirectory(backup);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var written = new List<string>();
        bool keepRecovery = false;
        try {
            using (var zip = new ZipArchive(payload, ZipArchiveMode.Read)) {
                foreach (var entry in zip.Entries) {
                    string name = entry.FullName;
                    if (String.IsNullOrEmpty(name) || name != Path.GetFileName(name) || name.Contains(":") || name.Contains("/") || name.Contains("\\") || !names.Add(name)) throw new IOException("잘못된 설치 파일 경로입니다.");
                    entry.ExtractToFile(Path.Combine(staged, name));
                }
            }
            foreach (string required in new[] { "RP6ScreenPad.exe", "RP6Pad.exe", "Nefarius.ViGEm.Client.dll", "GuiTask.ps1", "Setup.ps1" })
                if (!names.Contains(required)) throw new IOException("필수 설치 파일이 없습니다: " + required);
            Directory.CreateDirectory(destination);
            foreach (string name in names) {
                string target = Path.Combine(destination, name);
                if (File.Exists(target)) File.Copy(target, Path.Combine(backup, name));
            }
            try {
                foreach (string name in names) {
                    string target = Path.Combine(destination, name);
                    string replacement = target + ".rp6-new-" + Guid.NewGuid().ToString("N");
                    try {
                        File.Copy(Path.Combine(staged, name), replacement);
                        if (File.Exists(target)) File.Replace(replacement, target, null);
                        else File.Move(replacement, target);
                        written.Add(name);
                    } finally { if (File.Exists(replacement)) File.Delete(replacement); }
                }
            } catch {
                try {
                    foreach (string name in written) {
                        string old = Path.Combine(backup, name), target = Path.Combine(destination, name);
                        if (File.Exists(old)) File.Copy(old, target, true); else File.Delete(target);
                    }
                } catch (Exception recoveryError) {
                    keepRecovery = true;
                    throw new IOException("기존 파일 복구에 실패했습니다. 백업 위치: " + backup, recoveryError);
                }
                throw;
            }
        } finally { if (!keepRecovery) Directory.Delete(temp, true); }
    }
    [STAThread] static void Main() {
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        bool created;
        using (var instance = new System.Threading.Mutex(true, @"Local\RP6ScreenPadInstaller", out created)) {
            if (!created) { MessageBox.Show("설치 프로그램이 이미 실행 중입니다.", "RP6 ScreenPad"); return; }
            try { Application.Run(new Installer()); } finally { instance.ReleaseMutex(); }
        }
    }
}
