using AgOpenGPS.Core.Steering;
using AgOpenGPS.Core.Translations;
using AgOpenGPS.Forms;
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AgOpenGPS
{
    /// <summary>
    /// Shows how well the tractor steers on the line and in the turn, with one piece of advice for each.
    /// </summary>
    public class FormSteerCheck : Form
    {
        private static readonly Color Paper = Color.FromArgb(244, 244, 238);
        private static readonly Color Ink = Color.FromArgb(28, 30, 26);
        private static readonly Color Muted = Color.FromArgb(92, 96, 86);

        private readonly FormGPS mf;
        private readonly CSteerCheck check;
        private readonly Timer timer = new Timer { Interval = 500 };

        private readonly Label lineText, lineNumbers, turnText, turnNumbers, motorText;
        private readonly Button btnApply, btnUndo, btnTurn, btnMotor;

        private SteerAdvice advice;

        public FormSteerCheck(FormGPS callingForm)
        {
            mf = callingForm;
            check = mf.steerCheck;

            Name = nameof(FormSteerCheck);
            Text = gStr.gsSteerCheck;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Paper;
            ForeColor = Ink;
            ShowInTaskbar = false;

            var rows = new TableLayoutPanel
            {
                ColumnCount = 1,
                Width = 480,
                AutoSize = true,
                Padding = new Padding(18, 12, 18, 18)
            };
            Controls.Add(rows);

            AddHeading(rows, gStr.gsScLine);
            lineText = AddText(rows, 13F, Ink);
            lineNumbers = AddText(rows, 11F, Muted);
            btnApply = CreateButton(gStr.gsScApply, BtnApply_Click);
            btnUndo = CreateButton(string.Empty, BtnUndo_Click);
            AddButtons(rows, btnApply, btnUndo);

            AddHeading(rows, gStr.gsScTurn);
            turnText = AddText(rows, 13F, Ink);
            turnNumbers = AddText(rows, 11F, Muted);
            btnTurn = CreateButton(string.Empty, BtnTurn_Click);
            AddButtons(rows, btnTurn);

            AddHeading(rows, gStr.gsScMotor);
            motorText = AddText(rows, 13F, Ink);
            btnMotor = CreateButton(gStr.gsScMeasure, BtnMotor_Click);
            AddButtons(rows, btnMotor);

            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            timer.Tick += (s, e) => ShowState();
            timer.Start();
            ShowState();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Dispose();
            check.StopMeasuring(); // never leave the wheels moving without this window
            base.OnFormClosed(e);
        }

        #region Show

        private void ShowState()
        {
            ShowLine();
            ShowTurn();
            ShowMotor();
        }

        private void ShowLine()
        {
            LineResult line = check.Monitor.Line();
            advice = check.GetLineAdvice();

            lineText.Text = LineSentence(advice);
            lineNumbers.Text = line == null
                ? string.Empty
                : $"{gStr.gsScErrorAvg} {Length(line.RmsError)}     {gStr.gsScWeave} ±{Length(line.WeaveAmplitude)}";

            btnApply.Visible = advice.CanApply;
            btnUndo.Visible = check.Applied != null;
            if (check.Applied == null) return;

            btnUndo.Text = string.Format(gStr.gsScUndo, check.Applied.Current.ToString("0.#"));
            if (line != null)
                lineNumbers.Text = string.Format(gStr.gsScBetter, Length(line.RmsError), Length(check.ErrorBefore));
        }

        private string LineSentence(SteerAdvice a)
        {
            string from = a.Current.ToString("0.#"), to = a.Proposed.ToString("0.#");
            switch (a.Kind)
            {
                case SteerAdviceKind.Good: return gStr.gsScLineGood;
                case SteerAdviceKind.CheckWheelAngleSensor: return string.Format(gStr.gsScWasCheck, Math.Abs(a.Current).ToString("0.0"));
                case SteerAdviceKind.LowerGain: return string.Format(gStr.gsScLowerGain, from, to);
                case SteerAdviceKind.RaiseGain: return string.Format(gStr.gsScRaiseGain, from, to);
                case SteerAdviceKind.RaiseMinimum: return string.Format(gStr.gsScRaiseMin, from, to);
                case SteerAdviceKind.RaiseLookAhead: return string.Format(gStr.gsScRaiseLook, from, to);
                case SteerAdviceKind.CheckOffset: return string.Format(gStr.gsScOffset, Length(Math.Abs(a.Current)));
                default: return string.Format(gStr.gsScLineWait, Math.Ceiling(check.Monitor.SecondsMissing));
            }
        }

        private void ShowTurn()
        {
            TurnAdvice a = check.GetTurnAdvice();
            switch (a.Kind)
            {
                case TurnAdviceKind.Good: turnText.Text = gStr.gsScTurnGood; break;
                case TurnAdviceKind.RadiusTooSmall: turnText.Text = string.Format(gStr.gsScTurnRadius, Radius(a.Limit)); break;
                case TurnAdviceKind.TooFast: turnText.Text = string.Format(gStr.gsScTurnFast, Speed(a.Limit)); break;
                case TurnAdviceKind.UseTurnLookAhead: turnText.Text = gStr.gsScTurnLook; break;
                case TurnAdviceKind.CheckSteering: turnText.Text = gStr.gsScTurnSteer; break;
                default: turnText.Text = gStr.gsScTurnWait; break;
            }

            var last = check.Monitor.Turns.Skip(Math.Max(0, check.Monitor.Turns.Count - 4));
            string errors = string.Join("   ", last.Select(t => Length(Math.Max(t.MaxError, t.ExitError))));
            turnNumbers.Text = errors.Length == 0 ? string.Empty : $"{gStr.gsScLastTurns}: {errors}";

            btnTurn.Visible = !mf.isStanleyUsed;
            btnTurn.Text = $"{gStr.gsScTurnSeparate}: {(check.IsTurnLookAheadOn ? gStr.gsScTurnOff : gStr.gsScTurnOn)}";
        }

        private void ShowMotor()
        {
            btnMotor.Text = check.IsMeasuring ? gStr.gsScStop : gStr.gsScMeasure;

            if (check.IsMeasuring) motorText.Text = gStr.gsScMotorBusy;
            else if (check.HasMeasurementFailed) motorText.Text = gStr.gsScMotorFailed;
            else if (check.IsMotorKnown)
                motorText.Text = string.Format(gStr.gsScMotorKnown, check.Response.MaxRate.ToString("0"), check.Response.Lag.ToString("0.0"));
            else motorText.Text = gStr.gsScMotorUnknown;
        }

        private string Length(double metres)
        {
            return mf.isMetric ? (metres * 100).ToString("0.0") + " cm" : (metres * 39.3701).ToString("0.0") + " in";
        }

        private string Radius(double metres)
        {
            metres = Math.Ceiling(metres * 10) / 10;
            return mf.isMetric ? metres.ToString("0.0") + " m" : (metres * 3.28084).ToString("0.0") + " ft";
        }

        private string Speed(double kmh)
        {
            return mf.isMetric ? kmh.ToString("0.0") + " km/h" : (kmh * 0.621371).ToString("0.0") + " mph";
        }

        #endregion

        #region Buttons

        // The steer settings window writes back its own values when it closes
        private bool IsSteerSettingsOpen()
        {
            if (Application.OpenForms["FormSteer"] == null && Application.OpenForms["FormSteerWiz"] == null) return false;
            mf.TimedMessageBox(2500, gStr.gsSteerCheck, gStr.gsScCloseSteer);
            return true;
        }

        private void BtnApply_Click(object sender, EventArgs e)
        {
            if (IsSteerSettingsOpen()) return;
            check.Apply(advice); // exactly the values on the screen
            ShowState();
        }

        private void BtnUndo_Click(object sender, EventArgs e)
        {
            if (IsSteerSettingsOpen()) return;
            check.Undo();
            ShowState();
        }

        private void BtnTurn_Click(object sender, EventArgs e)
        {
            check.IsTurnLookAheadOn = !check.IsTurnLookAheadOn;
            ShowState();
        }

        private void BtnMotor_Click(object sender, EventArgs e)
        {
            if (check.IsMeasuring)
            {
                check.StopMeasuring();
            }
            else if (IsSteerSettingsOpen())
            {
                return;
            }
            else if (!check.CanMeasure)
            {
                mf.TimedMessageBox(4000, gStr.gsScMotor, gStr.gsScMotorStand);
            }
            else if (FormDialog.ShowQuestion(gStr.gsScMotor, gStr.gsScMotorAsk, DialogSeverity.Warning) == DialogResult.OK)
            {
                check.StartMeasuring();
            }
            ShowState();
        }

        #endregion

        #region Layout

        private static void AddHeading(TableLayoutPanel rows, string text)
        {
            rows.Controls.Add(new Label
            {
                Text = text,
                AutoSize = true,
                Font = new Font("Tahoma", 16F, FontStyle.Bold),
                Margin = new Padding(0, rows.Controls.Count == 0 ? 0 : 20, 0, 6)
            });
        }

        private static Label AddText(TableLayoutPanel rows, float size, Color color)
        {
            var label = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(440, 0),
                Font = new Font("Tahoma", size),
                ForeColor = color,
                Margin = new Padding(0, 0, 0, 6)
            };
            rows.Controls.Add(label);
            return label;
        }

        private static Button CreateButton(string text, EventHandler onClick)
        {
            var button = new Button
            {
                Text = text,
                AutoSize = true,
                MinimumSize = new Size(150, 56), // for a finger, in a moving cab
                Font = new Font("Tahoma", 12F, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                Margin = new Padding(0, 4, 10, 0)
            };
            button.FlatAppearance.BorderColor = Muted;
            button.Click += onClick;
            return button;
        }

        private static void AddButtons(TableLayoutPanel rows, params Control[] buttons)
        {
            var panel = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
            panel.Controls.AddRange(buttons);
            rows.Controls.Add(panel);
        }

        #endregion
    }
}
