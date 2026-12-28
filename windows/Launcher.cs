using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

// Opening this window never opens USB or starts the sender.
sealed class Launcher : Form {
    const string StopEvent = @"Local\RP6ScreenPadStop";
    readonly Button start = new Button { Text = "시작", AutoSize = true };
    readonly Button stop = new Button { Text = "중지", AutoSize = true, Enabled = false };
    readonly Label status = new Label { AutoSize = true, Text = "대기 중 — 시작을 누르면 RP6를 연결합니다." };
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 250 };
    Process sender;
    bool stopping, closing;

    Launcher() {
        Text = "RP6 ScreenPad";
        ClientSize = new Size(510, 180);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), FlowDirection = FlowDirection.TopDown, WrapContents = false };
        layout.Controls.Add(new Label { Text = "RP6 확장 화면 + 게임패드", AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        layout.Controls.Add(status);
        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 12, 0, 8) };
        buttons.Controls.Add(start); buttons.Controls.Add(stop); layout.Controls.Add(buttons);
        layout.Controls.Add(new Label { Text = "중지 후 파일 전송으로 돌아가려면 USB 케이블을 다시 연결하세요.", AutoSize = true });
        Controls.Add(layout);
        start.Click += delegate { StartSender(); };
        stop.Click += delegate { StopSender(); };
        timer.Tick += delegate { CheckSender(); };
        FormClosing += delegate(object s, FormClosingEventArgs e) {
            if (sender == null) return;
            e.Cancel = true; closing = true; StopSender();
        };
    }

    void StartSender() {
        if (sender != null) return;
        try {
            string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "RP6Pad.exe");
            sender = Process.Start(new ProcessStartInfo(exe, "--screen auto") {
                WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
                UseShellExecute = false, CreateNoWindow = true
            });
            stopping = false; start.Enabled = false; stop.Enabled = true;
            status.Text = "실행 중 — RP6 연결 대기 / 화면 전송 (screen.log 참고)";
            timer.Start();
        } catch (Exception e) {
            status.Text = "시작 실패";
            MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void StopSender() {
        if (sender == null) return;
        stopping = true; stop.Enabled = false;
        status.Text = "중지 중 — 확장 화면과 패드를 정리하고 있습니다.";
        SignalStop();
    }

    static void SignalStop() {
        EventWaitHandle signal;
        if (EventWaitHandle.TryOpenExisting(StopEvent, out signal)) {
            using (signal) signal.Set();
        }
    }

    void CheckSender() {
        if (sender == null) return;
        if (!sender.HasExited) {
            // Also covers Stop/Close clicked before the child creates its event.
            if (stopping) SignalStop();
            return;
        }
        int code = sender.ExitCode;
        sender.Dispose(); sender = null; timer.Stop();
        start.Enabled = true; stop.Enabled = false;
        status.Text = code == 0 ? "중지됨 — 다시 시작하려면 시작을 누르세요." :
            "송신기 종료 — 중복 실행 여부와 screen.log를 확인하세요.";
        if (closing) Close();
    }

    protected override void Dispose(bool disposing) {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }

    [STAThread]
    static void Main() {
        bool created;
        using (var instance = new Mutex(true, @"Local\RP6ScreenPadWindow", out created)) {
            if (!created) { MessageBox.Show("RP6 ScreenPad 창이 이미 열려 있습니다.", "RP6 ScreenPad"); return; }
            try {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Launcher());
            } finally { instance.ReleaseMutex(); }
        }
    }
}
