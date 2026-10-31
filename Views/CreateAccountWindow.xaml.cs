using System;
using System.Text.RegularExpressions;
using System.Windows;
using SmartIVStation.Services;

namespace SmartIVStation.Views
{
    public partial class CreateAccountWindow : Window
    {
        // The login screen reads this after successful creation
        public string NewUsername { get; private set; } = "";

        // username rule: lowercase letters, digits, dots (matches seed style: nurse.reyes)
        private static readonly Regex UsernameRegex =
            new Regex("^[a-z0-9.]{3,32}$");

        public CreateAccountWindow()
        {
            InitializeComponent();
        }

        private void BtnCreate_Click(object sender, RoutedEventArgs e)
        {
            ClearError();

            string fullName = TxtFullName.Text.Trim();
            string username = TxtUsername.Text.Trim();
            string password = TxtPassword.Password;
            string confirm = TxtConfirm.Password;
            string role = ((System.Windows.Controls.ComboBoxItem)CmbRole.SelectedItem).Content.ToString();

            // ============ VALIDATION ============
            if (fullName.Length < 2)
            {
                ShowError("Please enter the full name.");
                return;
            }
            if (!UsernameRegex.IsMatch(username))
            {
                ShowError("Username must be 3-32 characters: lowercase letters, numbers, dots only.");
                return;
            }

            // REAL DB check: username must be unique
            if (UserRepository.UserExists(username))
            {
                ShowError("That username is already taken. Choose another.");
                return;
            }
            if (password.Length < 6)
            {
                ShowError("Password must be at least 6 characters.");
                return;
            }
            if (password != confirm)
            {
                ShowError("Passwords do not match. Please retype them.");
                return;
            }

            // ============ DB INSERT (salted hash — same scheme as seeded users) ============
            try
            {
                UserRepository.CreateUser(username, password, fullName, role);
            }
            catch (Exception ex)
            {
                ShowError("Could not save the account: " + ex.Message);
                return;
            }

            MessageBox.Show("Account created for " + fullName +
                            " (" + username + ").\nYou can now sign in.",
                            "SmartIV", MessageBoxButton.OK, MessageBoxImage.Information);

            NewUsername = username;      // login screen prefills from this
            DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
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