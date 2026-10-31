using System.Windows;
using System.Windows.Media;
using SmartIVStation.Services;

namespace SmartIVStation.Views
{
    public partial class ForgotPasswordWindow : Window
    {
        // The login screen reads this after the dialog closes
        public string ResetUsername { get; private set; } = "";

        public ForgotPasswordWindow()
        {
            InitializeComponent();
            SetStep(1);
        }

        // ---------- Step indicator (UI only) ----------
        private void SetStep(int step)
        {
            var active = (Brush)TryFindResource("BrandGradient");
            var idle = (Brush)TryFindResource("CardBorderBrush");

            Dot1.Background = step >= 1 ? active : idle;
            Dot2.Background = step >= 2 ? active : idle;
            Dot3.Background = step >= 3 ? active : idle;
        }

        private void ShowError(string message)
        {
            TxtError.Text = message;
            TxtError.Visibility = Visibility.Visible;
        }

        private void ClearError()
        {
            TxtError.Visibility = Visibility.Collapsed;
        }

        // ---------- STEP 1 : identify account + issue code ----------
        private void BtnSendCode_Click(object sender, RoutedEventArgs e)
        {
            ClearError();
            string username = TxtUsername.Text.Trim();

            if (username.Length == 0)
            {
                ShowError("Please enter your username first.");
                return;
            }

            // REAL: check the SQLite Users table
            if (!UserRepository.UserExists(username))
            {
                ShowError("No account found with that username.");
                return;
            }

            ResetUsername = username;

            // REAL: generate a random 6-digit code, store it with a 10-minute expiry.
            // DEMO: we display it on screen because there is no email server.
            // TODO later: send via SMTP/SMS instead of showing it.
            string code = UserRepository.GenerateAndStoreResetCode(username);
            TxtDemoCode.Text = "📧 Demo mode — your code is: " + code +
                               "\n(In production this is emailed and never displayed.)";

            TxtSubheader.Text = "We sent a 6-digit verification code for @" + username + ".";
            PanelStep1.Visibility = Visibility.Collapsed;
            PanelStep2.Visibility = Visibility.Visible;
            TxtCode.Focus();
            SetStep(2);
        }

        // ---------- STEP 2 : verify code against DB ----------
        private void BtnVerifyCode_Click(object sender, RoutedEventArgs e)
        {
            ClearError();
            string entered = TxtCode.Text.Replace(" ", "");   // tolerate spaced display

            // REAL: matches the stored code AND checks the 10-minute expiry
            if (!UserRepository.ValidateResetCode(ResetUsername, entered))
            {
                ShowError("Incorrect or expired code. Request a new one if needed.");
                return;
            }

            PanelStep2.Visibility = Visibility.Collapsed;
            PanelStep3.Visibility = Visibility.Visible;
            TxtNewPassword.Focus();
            SetStep(3);
        }

        private void BtnResend_Click(object sender, RoutedEventArgs e)
        {
            ClearError();
            // REAL: generates a NEW code; the old one is overwritten in the DB,
            // so a previously sent code stops working immediately.
            // TODO later: add a 30 s cooldown between resends.
            string code = UserRepository.GenerateAndStoreResetCode(ResetUsername);
            TxtDemoCode.Text = "📧 Demo mode — a NEW code was sent: " + code +
                               "\n(Real email delivery will be integrated later.)";
        }

        // ---------- STEP 3 : write new password to DB ----------
        private void BtnReset_Click(object sender, RoutedEventArgs e)
        {
            ClearError();

            if (TxtNewPassword.Password.Length < 6)
            {
                ShowError("New password must be at least 6 characters.");
                return;
            }
            if (TxtNewPassword.Password != TxtConfirmPassword.Password)
            {
                ShowError("Passwords do not match. Please retype them.");
                return;
            }

            // REAL: new salt + hash, UPDATE in SQLite, reset code cleared
            UserRepository.UpdatePassword(ResetUsername, TxtNewPassword.Password);

            PanelStep3.Visibility = Visibility.Collapsed;
            TxtHeader.Text = "All done";
            TxtSubheader.Text = "Your password has been changed successfully.";
            PanelSuccess.Visibility = Visibility.Visible;

            Dot1.Opacity = 0.35;
            Dot2.Opacity = 0.35;
            Dot3.Opacity = 0.35;
        }

        // ---------- NAVIGATION ----------
        private void BtnBackToLogin_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;   // tells LoginWindow the reset succeeded
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}