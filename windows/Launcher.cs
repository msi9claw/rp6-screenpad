using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

sealed class Launcher : Form {
    const string StopEvent = @"Local\RP6ScreenPadStop";
    static readonly Color Ink = Color.FromArgb(25, 35, 55), Muted = Color.FromArgb(95, 110, 130), Blue = Color.FromArgb(35, 99, 235);
    readonly Button start = ActionButton("연결 시작", true);
    readonly Button stop = ActionButton("중지", false);
    readonly Label status = new Label { Text = "연결 대기", AutoSize = true, Font = new Font("맑은 고딕", 22, FontStyle.Bold), ForeColor = Ink };
    readonly Label hint = new Label { AutoSize = true, Text = "USB를 연결한 뒤 시작을 누르세요. 파일 전송 중에는 시작하지 않아도 됩니다.", ForeColor = Muted };
    readonly Label activity = new Label { AutoSize = true, Text = "설치가 처음이라면 아래 연결 준비에서 필수 항목을 확인하세요.", ForeColor = Muted };
    readonly Label startupNote = new Label { AutoSize = true, ForeColor = Muted };
    readonly CheckBox startup = new CheckBox { Text = "Windows 로그인 시 앱 열기 · 연결은 수동으로 시작", AutoSize = true };
    readonly Button check = ActionButton("연결 점검", false), install = ActionButton("필수 구성 요소 설치", false), bind = ActionButton("USB 연결 설정", false);
    readonly Button oldStop = ActionButton("기존 백그라운드 연결 중지", false);
    readonly Button migrate = ActionButton("이전 자동 시작 설정 교체", false);
    readonly ListView checks = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, BorderStyle = BorderStyle.None, HideSelection = false };
    readonly TextBox output = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(245, 247, 251), BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9) };
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 250 };
    readonly ConcurrentQueue<string> messages = new ConcurrentQueue<string>();
    Process sender, task;
    bool stopping, closing, refreshingStartup;
    string taskResult, taskOperation;
    string AppDirectory { get { return AppDomain.CurrentDomain.BaseDirectory; } }

    static Button ActionButton(string text, bool primary) {
        var b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16, 8, 16, 8), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            BackColor = primary ? Blue : Color.White, ForeColor = primary ? Color.White : Ink,
            Margin = new Padding(0, 0, 10, 0) };
        b.FlatAppearance.BorderColor = primary ? Blue : Color.FromArgb(216, 224, 235);
        return b;
    }
    static FlowLayoutPanel Row(params Control[] controls) {
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = new Padding(0, 6, 0, 6) };
        row.Controls.AddRange(controls); return row;
    }
    static TableLayoutPanel Card() {
        return new TableLayoutPanel { BackColor = Color.White, AutoSize = true, Dock = DockStyle.Top,
            ColumnCount = 1, Padding = new Padding(22), Margin = new Padding(0, 0, 0, 14) };
    }
    Launcher() {
        Text = "RP6 ScreenPad";
        Font = new Font("맑은 고딕", 10);
        ForeColor = Ink; BackColor = Color.FromArgb(240, 244, 249);
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(900, 780); MinimumSize = new Size(780, 700);
        StartPosition = FormStartPosition.CenterScreen;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(26), AutoScroll = true };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = new Label { Text = "RP6  /  SCREENPAD", AutoSize = true, Font = new Font("맑은 고딕", 18, FontStyle.Bold) };
        var version = new Label { Text = "v" + DesktopIntegration.Version + "   ·   USB 확장 화면 + 게임패드", AutoSize = true, ForeColor = Muted, Padding = new Padding(10, 10, 0, 0) };
        root.Controls.Add(Row(title, version));
        var connection = Card();
        connection.Controls.Add(new Label { Text = "CONNECTION", ForeColor = Blue, AutoSize = true });
        connection.Controls.Add(status); connection.Controls.Add(hint);
        stop.Enabled = false;
        connection.Controls.Add(Row(start, stop));
        connection.Controls.Add(new Label { Text = "중지 후 파일 전송으로 돌아가려면 USB 케이블을 다시 연결하세요.", ForeColor = Muted, AutoSize = true });
        connection.SizeChanged += delegate { hint.MaximumSize = new Size(Math.Max(240, connection.ClientSize.Width - connection.Padding.Horizontal), 0); };
        root.Controls.Add(connection);
        var settings = Card();
        settings.Controls.Add(startup); settings.Controls.Add(startupNote);
        settings.Controls.Add(Row(migrate, oldStop));
        settings.SizeChanged += delegate { startupNote.MaximumSize = new Size(Math.Max(240, settings.ClientSize.Width - settings.Padding.Horizontal), 0); };
        root.Controls.Add(settings);
        var tabs = new TabControl { Dock = DockStyle.Fill, MinimumSize = new Size(0, 260) };
        var setupTab = new TabPage("연결 준비") { BackColor = Color.White, Padding = new Padding(16) };
        var logTab = new TabPage("활동 기록") { Padding = new Padding(16) };
        var helpTab = new TabPage("도움말 / 업데이트") { BackColor = Color.White, Padding = new Padding(16) };
        var setup = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
        setup.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        setup.RowStyles.Add(new RowStyle(SizeType.AutoSize)); setup.RowStyles.Add(new RowStyle(SizeType.AutoSize)); setup.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        setup.Controls.Add(Row(check, install, bind)); setup.Controls.Add(activity); setup.Controls.Add(checks);
        checks.Columns.Add("점검 항목", 220); checks.Columns.Add("상태", 110); checks.Columns.Add("설명", 420);
        checks.Items.Add(new ListViewItem(new[] { "아직 점검하지 않았습니다", "대기", "연결 점검을 누르면 설치 상태를 확인합니다." }));
        setupTab.Controls.Add(setup); logTab.Controls.Add(output);
        var help = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        help.Controls.Add(new Label { Text = "처음 사용하시나요?", AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        help.Controls.Add(new Label { AutoSize = true, Text = "1. 필수 구성 요소 설치 → 설치 화면 안내를 따르세요.\n2. RP6에 RP6Touch.apk를 설치하고 USB 디버깅을 켜세요.\n3. USB를 연결하고 연결 시작 → RP6에서 액세서리 연결을 허용하세요.\n4. 최초 연결에 문제가 있으면 USB 연결 설정을 누르세요.\n\n자동 시작은 앱 창만 엽니다. 화면 전송은 연결 시작을 눌러야 켜집니다.\n업데이트는 새 설치 파일을 실행하고 같은 폴더에 설치하면 됩니다.", Padding = new Padding(0, 8, 0, 12) });
        var update = ActionButton("새 버전 / 설치 파일 받기", false);
        var folder = ActionButton("설치 폴더 / Android APK", false);
        var minimap = ActionButton("미니맵 열기", false);
        help.Controls.Add(Row(update, folder, minimap));
        helpTab.Controls.Add(help); tabs.TabPages.AddRange(new[] { setupTab, logTab, helpTab }); root.Controls.Add(tabs); Controls.Add(root);
        start.Click += delegate { StartSender(); }; stop.Click += delegate { StopSender(); };
        check.Click += delegate { StartTask("Check"); }; install.Click += delegate { StartTask("Install"); }; bind.Click += delegate { StartTask("Bind"); };
        update.Click += delegate { Open(DesktopIntegration.Releases); }; folder.Click += delegate { Open(AppDirectory); };
        minimap.Click += delegate { Open(Path.Combine(AppDirectory, "RP6Minimap.exe")); };
        oldStop.Click += delegate { SignalStop(); Append("기존 송신기에 중지 요청을 보냈습니다."); };
        migrate.Click += delegate { SetStartup(true); };
        startup.CheckedChanged += delegate { if (!refreshingStartup) SetStartup(startup.Checked); };
        timer.Tick += delegate { CheckSender(); CheckTask(); DrainMessages(); };
        Shown += delegate { RefreshStartup(); timer.Start(); };
        FormClosing += delegate(object s, FormClosingEventArgs e) {
            if (task != null) { e.Cancel = true; activity.Text = "진행 중인 작업이 끝난 뒤 창을 닫아주세요."; return; }
            if (sender == null) return;
            e.Cancel = true; closing = true; StopSender();
        };
    }
    void Open(string path) {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception e) { Error(e.Message); }
    }
    void Error(string message) { Append(message); MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
    void Append(string line) {
        if (output.TextLength > 50000) output.Text = output.Text.Substring(output.TextLength - 30000);
        output.AppendText(line + Environment.NewLine);
    }
    void RefreshStartup() {
        refreshingStartup = true;
        try {
            bool exists = File.Exists(DesktopIntegration.StartupLink);
            bool current = DesktopIntegration.IsCurrentStartup(Application.ExecutablePath);
            startup.Checked = exists;
            migrate.Visible = exists && !current;
            startupNote.Text = exists && !current ? "이전 자동 연결 설정이 남아 있습니다. 아래 버튼으로 교체하세요." :
                current ? "로그인 시 앱만 엽니다. 시작을 누르기 전에는 USB를 변경하지 않습니다." : "자동 시작 꺼짐 · 필요할 때 앱을 직접 여세요.";
        } catch (Exception e) { startupNote.Text = "자동 시작 설정을 읽지 못했습니다: " + e.Message; }
        finally { refreshingStartup = false; }
    }
    void SetStartup(bool enabled) {
        try { DesktopIntegration.SetStartup(enabled, Application.ExecutablePath); }
        catch (Exception e) { Error("자동 시작 설정 실패: " + e.Message); }
        RefreshStartup();
    }
    void StartSender() {
        if (sender != null || task != null) return;
        try {
            sender = Process.Start(new ProcessStartInfo(Path.Combine(AppDirectory, "RP6Pad.exe"), "--screen auto") {
                WorkingDirectory = AppDirectory, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            });
            sender.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) messages.Enqueue(e.Data); };
            sender.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) messages.Enqueue(e.Data); };
            sender.BeginOutputReadLine(); sender.BeginErrorReadLine();
            stopping = false; start.Enabled = false; stop.Enabled = true;
            status.Text = "RP6 연결 기다리는 중"; status.ForeColor = Blue;
            hint.Text = "USB를 연결하고 RP6에서 액세서리 연결을 허용하세요.";
            timer.Start(); UpdateActions();
        } catch (Exception e) { status.Text = "시작하지 못했습니다"; Error(e.Message); }
    }
    void StopSender() {
        if (sender == null) return;
        stopping = true; stop.Enabled = false; status.Text = "연결 정리 중";
        hint.Text = "확장 화면과 패드를 정리하고 있습니다. 잠시 기다려주세요."; SignalStop();
    }
    static void SignalStop() {
        EventWaitHandle signal;
        if (EventWaitHandle.TryOpenExisting(StopEvent, out signal)) { using (signal) signal.Set(); }
    }
    void DrainMessages() {
        string line;
        while (messages.TryDequeue(out line)) {
            Append(line);
            if (sender == null || stopping) continue;
            if (line.StartsWith("720p ") && line.Contains("acknowledged")) { status.Text = "화면 전송 중"; status.ForeColor = Color.FromArgb(20, 135, 95); hint.Text = line; }
            else if (line.StartsWith("Waiting for RP6")) { status.Text = "RP6 연결 기다리는 중"; hint.Text = "USB 케이블과 RP6의 USB 디버깅 설정을 확인하세요."; }
            else if (line.StartsWith("Session ended:")) { status.Text = "연결 다시 시도 중"; status.ForeColor = Color.FromArgb(170, 100, 20); hint.Text = "연결 점검 또는 USB 연결 설정을 확인하세요. 자세한 내용은 활동 기록에 있습니다."; }
        }
    }
    void CheckSender() {
        if (sender == null) return;
        if (!sender.HasExited) { if (stopping) SignalStop(); return; }
        sender.WaitForExit(); DrainMessages();
        int code = sender.ExitCode; sender.Dispose(); sender = null;
        start.Enabled = task == null; stop.Enabled = false; status.ForeColor = Ink;
        status.Text = code == 0 ? "연결 중지됨" : "연결을 시작하지 못했습니다";
        hint.Text = code == 0 ? "필요할 때 다시 시작하세요. 파일 전송은 케이블을 다시 연결하세요." : "기존 백그라운드 연결을 중지하거나 활동 기록을 확인하세요.";
        UpdateActions(); if (closing) Close();
    }
    void UpdateActions() {
        check.Enabled = task == null; install.Enabled = task == null && sender == null;
        bind.Enabled = task == null; start.Enabled = task == null && sender == null;
        oldStop.Enabled = task == null && sender == null;
    }
    void StartTask(string operation) {
        if (task != null || (operation == "Install" && sender != null)) return;
        string script = Path.Combine(AppDirectory, "GuiTask.ps1");
        if (!File.Exists(script)) { Error("설치 파일이 빠져 있습니다. 새 설치 파일로 앱을 다시 설치하세요."); return; }
        if (operation == "Install" && MessageBox.Show(this, "빠진 구성 요소(ViGEmBus, Apollo, FFmpeg)를 다운로드하고 설치합니다.\n설치 화면과 관리자 권한 요청이 표시될 수 있습니다. 계속할까요?", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
        try {
            taskResult = Path.Combine(Path.GetTempPath(), "RP6-task-" + Guid.NewGuid().ToString("N") + ".txt");
            string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            var info = new ProcessStartInfo(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + script + "\" -Operation " + operation + " -ResultPath \"" + taskResult + "\"") {
                WorkingDirectory = AppDirectory, UseShellExecute = operation == "Bind", CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
            };
            if (operation == "Bind") info.Verb = "runas";
            taskOperation = operation; task = Process.Start(info);
            activity.Text = operation == "Check" ? "설치 상태를 점검하고 있습니다…" : operation == "Bind" ? "USB 설정 중… 관리자 권한 요청을 허용하세요." : "필수 구성 요소 설치 중… 설치 화면의 안내를 따라주세요.";
            UpdateActions(); timer.Start();
        } catch (System.ComponentModel.Win32Exception e) { CleanupTask(); activity.Text = e.NativeErrorCode == 1223 ? "권한 요청이 취소되었습니다." : "실행 실패: " + e.Message; }
        catch (Exception e) { CleanupTask(); Error(e.Message); }
    }
    void CheckTask() {
        if (task == null || !task.HasExited) return;
        int code = task.ExitCode;
        string result = "";
        try {
            result = File.Exists(taskResult) ? File.ReadAllText(taskResult) : "작업 결과가 없습니다.";
            if (code == 0 && taskOperation == "Check") ShowChecks(result);
            else Append(result);
            activity.Text = code == 0 ? (taskOperation == "Check" ? "점검 완료 · 아래 결과를 확인하세요." : "작업 완료 · 연결 점검으로 상태를 확인하세요.") : "작업 실패 · 활동 기록에서 오류를 확인하세요.";
        } catch (Exception e) { Append(result); Append(e.Message); activity.Text = "결과를 읽지 못했습니다. 활동 기록을 확인하세요."; }
        finally { CleanupTask(); }
    }
    void ShowChecks(string json) {
        var rows = new JavaScriptSerializer().DeserializeObject(json) as object[];
        if (rows == null) throw new IOException("잘못된 점검 결과");
        checks.Items.Clear();
        foreach (System.Collections.Generic.Dictionary<string, object> row in rows) {
            string name = Convert.ToString(row["Item"]), state = Convert.ToString(row["State"]), detail = Convert.ToString(row["Detail"]);
            if (name.StartsWith("Windows")) name = "Windows 64비트";
            else if (name.StartsWith("RP6Pad")) name = "앱 구성 파일";
            else if (name.StartsWith("ViGEm")) name = "게임패드 드라이버";
            else if (name.StartsWith("Sudo")) name = "확장 화면 드라이버";
            else if (name.StartsWith("FFmpeg")) name = "영상 전송 도구";
            else if (name.StartsWith("Hardware")) name = "하드웨어 인코더";
            else if (name.StartsWith("RP6 accessory")) name = "RP6 USB 연결";
            else if (name == "Start at logon") name = "자동 시작";
            else if (name == "Sender process") name = "화면 송신기";
            if (state == "MISSING") detail = name == "RP6 USB 연결" ? "시작 후 RP6 연결을 확인하고, 최초 연결이면 USB 연결 설정을 실행하세요." : "필수 구성 요소 설치를 누르세요. 설치 후에도 같으면 활동 기록을 확인하세요.";
            var item = new ListViewItem(new[] { name, state == "OK" ? "정상" : state == "MISSING" ? "확인 필요" : state, detail });
            item.ForeColor = state == "MISSING" || state == "LEGACY AUTO-CONNECT" ? Color.FromArgb(170, 100, 20) : Ink;
            checks.Items.Add(item);
        }
        Append(json);
    }
    void CleanupTask() {
        if (task != null) { task.Dispose(); task = null; }
        try { if (taskResult != null && File.Exists(taskResult)) File.Delete(taskResult); } catch (IOException) { }
        taskResult = null; UpdateActions();
    }
    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    [STAThread] static void Main() {
        bool created;
        using (var instance = new Mutex(true, @"Local\RP6ScreenPadWindow", out created)) {
            if (!created) { MessageBox.Show("RP6 ScreenPad 창이 이미 열려 있습니다.", "RP6 ScreenPad"); return; }
            try { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new Launcher()); }
            finally { instance.ReleaseMutex(); }
        }
    }
}
