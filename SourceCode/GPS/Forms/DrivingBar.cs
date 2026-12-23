using AgOpenGPS.Core.Translations;
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AgOpenGPS
{
    /// <summary>
    /// The things needed while driving, large and in one place on the map: move the line and steer.
    /// Shown as soon as there is an active line.
    /// </summary>
    public class DrivingBar : FlowLayoutPanel
    {
        private const int ButtonHeight = 76;
        private const int Gap = 6;

        private static readonly Color Ink = Color.FromArgb(23, 32, 27);
        private static readonly Color Paper = Color.FromArgb(242, 243, 239);
        private static readonly Color Active = Color.FromArgb(194, 65, 12);
        private static readonly double[] StepsInCm = { 2, 5, 10, 20, 50 };

        private readonly FormGPS mf;
        private readonly Timer timer = new Timer { Interval = 200 };
        private readonly Button btnStep, btnSteer;

        public DrivingBar(FormGPS callingForm)
        {
            mf = callingForm;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            WrapContents = false;
            Padding = new Padding(Gap, Gap, 0, Gap);
            BackColor = Ink;
            Visible = false;

            Add("\u25C4", 88, 26F, (s, e) => mf.trk.NudgeTrack(-Step));
            btnStep = Add(string.Empty, 96, 13F, (s, e) => NextStep());
            Add("\u25BA", 88, 26F, (s, e) => mf.trk.NudgeTrack(Step));
            Add(gStr.gsBarLineHere, 110, 13F, (s, e) => mf.trk.SnapToPivot());
            btnSteer = Add(string.Empty, 160, 18F, (s, e) => mf.btnAutoSteer.PerformClick());

            timer.Tick += (s, e) => ShowState();
            timer.Start();
        }

        private static double Step => Properties.ToolSettings.Default.setAS_snapDistance * 0.01;

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }

        private void NextStep()
        {
            double now = Properties.ToolSettings.Default.setAS_snapDistance;
            double next = StepsInCm.FirstOrDefault(x => x > now + 0.1);
            Properties.ToolSettings.Default.setAS_snapDistance = next > 0 ? next : StepsInCm[0];
            if (!mf.isEasyDriveMode) Properties.ToolSettings.Default.Save();
            ShowState();
        }

        private void ShowState()
        {
            bool isNeeded = mf.isJobStarted && mf.trk.idx > -1 && !mf.ct.isContourBtnOn;
            if (Visible != isNeeded)
            {
                Visible = isNeeded;
                if (isNeeded) BringToFront();
            }
            if (!isNeeded) return;

            double cm = Properties.ToolSettings.Default.setAS_snapDistance;
            SetText(btnStep, mf.isMetric ? cm.ToString("0.#") + " cm" : (cm / 2.54).ToString("0.#") + " in");

            bool isOn = mf.isBtnAutoSteerOn;
            SetText(btnSteer, isOn ? gStr.gsBarSteering : gStr.gsBarSteer);
            btnSteer.BackColor = isOn ? Active : Paper;
            btnSteer.ForeColor = isOn ? Color.White : Ink;

            // Just above the section buttons, wherever those are now
            Control below = mf.btnSection1Man.Visible ? mf.btnSection1Man : mf.btnZone1.Visible ? mf.btnZone1 : null;
            int bottom = below?.Top ?? mf.oglMain.Bottom - 10;
            Location = new Point(mf.oglMain.Left + (mf.oglMain.Width - Width) / 2, bottom - Height - 8);
        }

        private static void SetText(Button button, string text)
        {
            if (button.Text != text) button.Text = text;
        }

        private Button Add(string text, int width, float size, EventHandler onClick)
        {
            var button = new BarButton
            {
                Text = text,
                Size = new Size(width, ButtonHeight),
                Font = new Font("Tahoma", size, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat,
                BackColor = Paper,
                ForeColor = Ink,
                Margin = new Padding(0, 0, Gap, 0)
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += onClick;
            Controls.Add(button);
            return button;
        }

        // Keeps the keyboard shortcuts of the main window working after a press
        private sealed class BarButton : Button
        {
            public BarButton()
            {
                SetStyle(ControlStyles.Selectable, false);
            }
        }
    }
}
