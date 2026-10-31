using System.Windows;
using SmartIVStation.Services;

namespace SmartIVStation.Views
{
    public partial class LoginWindow : Window
    {
        public LoginWindow()
        {
            InitializeComponent();
        }

        // Login → Dashboard (now with REAL database authentication)
        private void BtnSignIn_Click(object sender, RoutedEventArgs e)
        {
            ClearError();

            string username = TxtUsername.Text.Trim();

            if (username.Length == 0 || TxtPassword.Password.Length == 0)
            {
                ShowError("Please enter your username and password.");
                return;
            }

            // REAL check against the SQLite Users table (salted SHA-256)
            LoginResult result = UserRepository.ValidateLogin(username, TxtPassword.Password);

            if (!result.Success)
            {
                ShowError(result.Message);   // "Account not found" / "Incorrect password"
                return;
            }

            // DashboardWindow derives the display name from "nurse.bernaldez"
            // (ToDisplayName / GetInitials still work unchanged)
            var dashboard = new DashboardWindow(username);
            dashboard.Show();
            this.Close();
        }

        // NAVIGATION ONLY: Login → Forgot Password (dialog), returns to Login on success
        private void BtnForgotPassword_Click(object sender, RoutedEventArgs e)
        {
            var forgot = new ForgotPasswordWindow { Owner = this };
            bool? result = forgot.ShowDialog();

            if (result == true)
            {
                TxtUsername.Text = forgot.ResetUsername;
                TxtPassword.Clear();
                TxtResetDone.Visibility = Visibility.Visible;
                ClearError();
            }
        }
        // NAVIGATION ONLY: Login → Create Account (dialog), returns with username prefilled
        private void BtnCreateAccount_Click(object sender, RoutedEventArgs e)
        {
            var create = new CreateAccountWindow { Owner = this };
            bool? result = create.ShowDialog();

            if (result == true)
            {
                TxtUsername.Text = create.NewUsername;
                TxtPassword.Clear();
                ClearError();
                TxtUsername.Focus();
            }
        }

        private void ShowError(string msg)
        {
            TxtError.Text = msg;
            TxtError.Visibility = Visibility.Visible;
        }

        private void ClearError()
        {
            TxtError.Visibility = Visibility.Collapsed;
        }
    }
}