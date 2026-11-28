using System;
using System.Windows;
using System.Windows.Input;
using PlayerSupportClient.Services;

namespace PlayerSupportClient
{
    public partial class MainWindow : Window
    {
        private readonly ApiService _apiService = new ApiService();

        public MainWindow()
        {
            InitializeComponent();
            WindowTransitionHelper.AttachFadeIn(this, 160);

            this.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                    this.DragMove();
            };
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            WindowTransitionHelper.CloseWithFade(this, shutdownApp: true);
        }

        private async void LoginButton_Click(object sender, RoutedEventArgs e)
        {
            string login = UsernameBox.Text;
            string password = PasswordBox.Password;

            if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(password))
            {
                ShowError("Заполни все поля, бака! 💢");
                return;
            }

            SetControlsEnabled(false);

            try
            {
                var user = await _apiService.LoginAsync(login, password);

                if (user != null)
                {
                    GameLauncherWindow launcher = new GameLauncherWindow(user);
                    WindowTransitionHelper.SwitchWindow(this, launcher);
                }
                else
                {
                    ShowError("Неверный логин или пароль 💔");
                }
            }
            catch (Exception ex)
            {
                ShowError($"Сервер спит или недоступен 💤\n{ex.Message}");
            }
            finally
            {
                SetControlsEnabled(true);
            }
        }

        private void SetControlsEnabled(bool isEnabled)
        {
            UsernameBox.IsEnabled = isEnabled;
            PasswordBox.IsEnabled = isEnabled;
            LoginButton.IsEnabled = isEnabled;
            LoginButton.Content = isEnabled ? "войти ✨" : "загрузка...";
        }

        private void ShowError(string message)
        {
            ErrorWindow errorWindow = new ErrorWindow(message, "Ошибка входа 💔");
            errorWindow.Owner = this;
            errorWindow.ShowDialog();
        }
    }
}
