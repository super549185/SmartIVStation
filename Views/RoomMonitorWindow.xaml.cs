using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SmartIVStation.Views
{
    public partial class RoomMonitorWindow : Window
    {
        private bool _flowHalted = true;   // starts halted (bubble event), like the mockup

        public RoomMonitorWindow() : this("Room 101") { }

        public RoomMonitorWindow(string roomName)
        {
            InitializeComponent();
            TxtRoomTitle.Text = roomName + " · IV Monitor";
        }

        // NAVIGATION ONLY: Room Monitor → Dashboard
        private void BtnBack_Click(object sender, RoutedEventArgs e)
        {
            var dashboard = new DashboardWindow();
            dashboard.Show();
            this.Close();
        }

        // UI-only: slider updates the setpoint number
        private void SldSetpoint_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (TxtSetpoint != null)
                TxtSetpoint.Text = ((int)e.NewValue).ToString();
        }

        // UI-only: 30/60/90 quick presets
        private void Preset_Click(object sender, RoutedEventArgs e)
        {
            SldSetpoint.Value = double.Parse((string)((Button)sender).Tag);
        }

        private void BtnAcknowledge_Click(object sender, RoutedEventArgs e)
        {
            ResumeFlow();
        }

        private void BtnEStop_Click(object sender, RoutedEventArgs e)
        {
            if (_flowHalted)
                ResumeFlow();
            else
                HaltFlow("EMERGENCY STOP ACTIVATED — servo halted, clamp locked.");
        }

        // ---------- UI-only fail-safe visuals (real MQTT/servo logic later) ----------
        private void ResumeFlow()
        {
            _flowHalted = false;
            BannerCritical.Visibility = Visibility.Collapsed;

            TxtDripVal.Text = "61";
            TxtDripVal.Foreground = (Brush)TryFindResource("OkBrush");
            TxtDripSub.Text = "Target 60 DPM · on target";

            TxtFlowVal.Text = "183 mL/h";
            TxtFlowVal.Foreground = (Brush)TryFindResource("InkBrush");
            TxtFlowSub.Text = "mL / hour (macro-drip 20 gtt/mL)";

            ChipServo.Background = (Brush)TryFindResource("OkSoftBrush");
            TxtServoChip.Text = "SERVO ACTIVE";
            TxtServoChip.Foreground = (Brush)TryFindResource("OkBrush");

            BtnEStop.Content = "■  EMERGENCY STOP — CLOSE ROLL CLAMP & HALT SERVO";
        }

        private void HaltFlow(string reason)
        {
            _flowHalted = true;
            TxtBannerTitle.Text = reason;
            BannerCritical.Visibility = Visibility.Visible;

            TxtDripVal.Text = "0";
            TxtDripVal.Foreground = (Brush)TryFindResource("DangerBrush");
            TxtDripSub.Text = "Target 60 DPM · halted";

            TxtFlowVal.Text = "0 mL/h";
            TxtFlowVal.Foreground = (Brush)TryFindResource("DangerBrush");
            TxtFlowSub.Text = "was 183 mL/h";

            ChipServo.Background = (Brush)TryFindResource("DangerSoftBrush");
            TxtServoChip.Text = "SERVO HALTED";
            TxtServoChip.Foreground = (Brush)TryFindResource("DangerBrush");

            BtnEStop.Content = "▶  RESUME FLOW";
        }
    }
}