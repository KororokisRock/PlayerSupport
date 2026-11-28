using System;
using System.Windows;
using System.Windows.Media.Animation;

namespace PlayerSupportClient.Services
{
    public static class WindowTransitionHelper
    {
        private static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        private static readonly IEasingFunction EaseInOut = new CubicEase { EasingMode = EasingMode.EaseInOut };

        /// <summary>
        /// Плавное появление окна при открытии (по умолчанию 160 мс).
        /// </summary>
        public static void AttachFadeIn(Window window, double durationMs = 160)
        {
            window.Opacity = 0;
            window.Loaded += (_, _) =>
            {
                var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(durationMs))
                {
                    EasingFunction = EaseOut
                };
                window.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            };
        }

        /// <summary>
        /// Плавный кросс-фейд переход от текущего окна к новому (130 мс исчезновение / 170 мс появление).
        /// </summary>
        public static void SwitchWindow(Window currentWindow, Window nextWindow, double fadeOutMs = 130, double fadeInMs = 170)
        {
            currentWindow.IsHitTestVisible = false;

            nextWindow.Opacity = 0;
            nextWindow.Show();

            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(fadeInMs))
            {
                EasingFunction = EaseOut
            };
            nextWindow.BeginAnimation(UIElement.OpacityProperty, fadeIn);

            var fadeOut = new DoubleAnimation(currentWindow.Opacity, 0, TimeSpan.FromMilliseconds(fadeOutMs))
            {
                EasingFunction = EaseInOut
            };
            fadeOut.Completed += (_, _) => currentWindow.Close();
            currentWindow.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        /// <summary>
        /// Плавное закрытие окна или выход из приложения (120 мс).
        /// </summary>
        public static void CloseWithFade(Window window, bool shutdownApp = false, double durationMs = 120)
        {
            window.IsHitTestVisible = false;
            var fadeOut = new DoubleAnimation(window.Opacity, 0, TimeSpan.FromMilliseconds(durationMs))
            {
                EasingFunction = EaseInOut
            };
            fadeOut.Completed += (_, _) =>
            {
                if (shutdownApp)
                    Application.Current.Shutdown();
                else
                    window.Close();
            };
            window.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        /// <summary>
        /// Быстрое плавное появление внутренней панели при переключении вкладок (140 мс).
        /// </summary>
        public static void AnimatePanelIn(UIElement panel, double durationMs = 140)
        {
            panel.Opacity = 0;
            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(durationMs))
            {
                EasingFunction = EaseOut
            };
            panel.BeginAnimation(UIElement.OpacityProperty, fadeIn);
        }
    }
}
