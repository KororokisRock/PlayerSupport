using System.Windows;
using PlayerSupportClient.Services;

namespace PlayerSupportClient
{
    public partial class ErrorWindow : Window
    {
        public bool IsConfirmed { get; private set; }

        public ErrorWindow(string message, string? title = null, bool isConfirmation = false)
        {
            InitializeComponent();
            WindowTransitionHelper.AttachFadeIn(this, 130);

            TitleText.Text = string.IsNullOrWhiteSpace(title)
                ? (isConfirmation ? "Подтверждение" : "Уведомление")
                : title;
            MessageText.Text = message;

            if (isConfirmation)
            {
                CancelButton.Visibility = Visibility.Visible;
                OkButton.Content = "Да, удалить";
            }

            this.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
                    this.DragMove();
            };
        }

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            IsConfirmed = true;
            WindowTransitionHelper.CloseWithFade(this, shutdownApp: false, durationMs: 100);
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            IsConfirmed = false;
            WindowTransitionHelper.CloseWithFade(this, shutdownApp: false, durationMs: 100);
        }
    }
}
