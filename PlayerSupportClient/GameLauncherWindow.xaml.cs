using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using PlayerSupportClient.Models;
using PlayerSupportClient.Services;

namespace PlayerSupportClient
{
    public partial class GameLauncherWindow : Window
    {
        private readonly UserDto _currentUser;

        // 4 разные вытянутые формы лепестков сакуры (строго положительные координаты, без «сердечек»)
        private static readonly Geometry[] PetalGeometries = CreateFrozenGeometries();

        private static readonly Color[] PetalLightColors =
        {
            Color.FromRgb(255, 232, 241),
            Color.FromRgb(255, 222, 235),
            Color.FromRgb(255, 240, 246),
            Color.FromRgb(253, 212, 228)
        };

        private static readonly Color[] PetalDeepColors =
        {
            Color.FromRgb(245, 166, 196),
            Color.FromRgb(240, 152, 186),
            Color.FromRgb(248, 178, 205),
            Color.FromRgb(236, 142, 178)
        };

        private static readonly Brush PetalStrokeBrush = CreateFrozenBrush(Color.FromArgb(145, 222, 128, 164));

        private readonly Random _rng = new();
        private readonly List<SakuraPetal> _petals = new();
        private readonly List<BurstParticle> _particles = new();
        private readonly Stopwatch _clock = new();
        private double _lastFrameTime;
        private double _spawnAccumulator;
        private bool _isSakuraStarted;
        private const int MaxPetals = 26;

        private sealed class SakuraPetal
        {
            public Path Visual { get; init; } = null!;
            public ScaleTransform Scale { get; init; } = null!;
            public SkewTransform Skew { get; init; } = null!;
            public RotateTransform Rotate { get; init; } = null!;
            public TranslateTransform Translate { get; init; } = null!;
            public double Width { get; init; }
            public double Height { get; init; }
            public double BaseOpacity { get; init; }
            public double X { get; set; }
            public double Y { get; set; }
            public double FallSpeed { get; set; }
            public double WindSpeed { get; set; }
            public double SwayPhase { get; set; }
            public double SwayFrequency { get; set; }
            public double SwayAmplitude { get; set; }
            public double Angle { get; set; }
            public double SpinSpeed { get; set; }
            // Параметры 3D-переворота и покачивания спрайта
            public double FlipPhase { get; set; }
            public double FlipSpeed { get; set; }
            public double TiltPhase { get; set; }
            public double TiltSpeed { get; set; }
        }

        private sealed class BurstParticle
        {
            public UIElement Visual { get; init; } = null!;
            public ScaleTransform Scale { get; init; } = null!;
            public RotateTransform Rotate { get; init; } = null!;
            public TranslateTransform Translate { get; init; } = null!;
            public double X { get; set; }
            public double Y { get; set; }
            public double Vx { get; set; }
            public double Vy { get; set; }
            public double Angle { get; set; }
            public double SpinSpeed { get; set; }
            public double Age { get; set; }
            public double Lifetime { get; set; }
        }

        private static Geometry[] CreateFrozenGeometries()
        {
            string[] rawPaths =
            {
                // 1. Классический вытянутый лепесток с мягким изгибом
                "M 10,0 C 17,4 20,14 16,24 C 14,29 11,32 9,34 C 7,31 3,26 2,19 C 0,11 4,4 10,0 Z",
                // 2. Изогнутый лепесток на ветру
                "M 6,0 C 15,2 22,11 21,21 C 20,28 15,33 11,36 C 9,30 4,24 2,16 C 0,9 2,3 6,0 Z",
                // 3. Узкий изящный лепесток
                "M 7,0 C 13,5 15,15 12,26 C 10,31 8,34 6,36 C 4,31 1,24 1,15 C 1,8 3,3 7,0 Z",
                // 4. Чуть более широкий лепесток с деликатным кончиком
                "M 9,2 C 13,0 17,2 19,6 C 22,13 21,23 14,31 C 12,34 10,35 9,36 C 6,31 2,24 1,15 C 0,8 4,2 8,3 C 9,3.5 9,2.5 9,2 Z"
            };

            var list = new Geometry[rawPaths.Length];
            for (int i = 0; i < rawPaths.Length; i++)
            {
                var g = Geometry.Parse(rawPaths[i]);
                g.Freeze();
                list[i] = g;
            }
            return list;
        }

        private static Brush CreateFrozenBrush(Color color)
        {
            var b = new SolidColorBrush(color);
            b.Freeze();
            return b;
        }

        public GameLauncherWindow(UserDto user)
        {
            InitializeComponent();
            _currentUser = user;
            PlayerNameText.Text = $"Привет, {user.Username}! 🌸";

            bool isSpecialist =
                string.Equals(user.Role, "Admin", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(user.Role, "Specialist", StringComparison.OrdinalIgnoreCase);

            RoleBadgeText.Text = isSpecialist ? "Роль: Специалист поддержки 🛡️" : "Роль: Игрок 🎮";

            if (isSpecialist)
            {
                AdminButton.Visibility = Visibility.Visible;
            }

            // Перетаскивание окна работает только через верхнюю розовую полосу (TitleBar_MouseLeftButtonDown)

            this.Loaded += GameLauncherWindow_Loaded;
            this.Closed += GameLauncherWindow_Closed;
        }

        private void GameLauncherWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (_isSakuraStarted) return;
            _isSakuraStarted = true;

            double width = SakuraCanvas.ActualWidth > 0 ? SakuraCanvas.ActualWidth : this.Width;
            double height = SakuraCanvas.ActualHeight > 0 ? SakuraCanvas.ActualHeight : this.Height;

            for (int i = 0; i < 20; i++)
            {
                SpawnPetal(startX: _rng.NextDouble() * width, startY: _rng.NextDouble() * height);
            }

            _clock.Restart();
            _lastFrameTime = _clock.Elapsed.TotalSeconds;
            // CompositionTarget.Rendering синхронизирован с VSync (60-144 FPS) без джиттера таймера
            CompositionTarget.Rendering += OnSakuraRendering;
        }

        private void GameLauncherWindow_Closed(object? sender, EventArgs e)
        {
            CompositionTarget.Rendering -= OnSakuraRendering;
            _clock.Stop();
        }

        private void SpawnPetal(double? startX = null, double? startY = null)
        {
            double width = SakuraCanvas.ActualWidth > 0 ? SakuraCanvas.ActualWidth : this.Width;

            // Разная глубина (параллакс): мелкие летят чуть мягче и прозрачнее, крупные — ближе и заметнее
            double depth = _rng.NextDouble(); // 0.0 (далеко) .. 1.0 (близко)
            double petalHeight = 16 + depth * 18; // 16..34 px
            double petalWidth = petalHeight * (0.48 + _rng.NextDouble() * 0.16);
            double baseOpacity = 0.65 + depth * 0.30;

            int colorIdx = _rng.Next(PetalLightColors.Length);
            var brush = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(PetalLightColors[colorIdx], 0.0),
                    new GradientStop(PetalDeepColors[colorIdx], 0.65),
                    new GradientStop(Color.FromRgb(255, 224, 236), 1.0)
                },
                new Point(0.1, 0.0),
                new Point(0.9, 1.0));
            brush.Freeze();

            var scale = new ScaleTransform(1, 1);
            var skew = new SkewTransform(0, 0);
            var rotate = new RotateTransform(_rng.NextDouble() * 360);
            var translate = new TranslateTransform(0, 0);

            var group = new TransformGroup();
            group.Children.Add(scale);
            group.Children.Add(skew);
            group.Children.Add(rotate);
            group.Children.Add(translate);

            var path = new Path
            {
                Data = PetalGeometries[_rng.Next(PetalGeometries.Length)],
                Stretch = Stretch.Fill,
                Width = petalWidth,
                Height = petalHeight,
                Fill = brush,
                Stroke = PetalStrokeBrush,
                StrokeThickness = 0.85,
                Opacity = baseOpacity,
                Cursor = Cursors.Hand,
                RenderTransform = group,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };

            double x = startX ?? (_rng.NextDouble() * (width + 100) - 50);
            double y = startY ?? (-petalHeight - _rng.NextDouble() * 35);
            translate.X = x;
            translate.Y = y;

            var petal = new SakuraPetal
            {
                Visual = path,
                Scale = scale,
                Skew = skew,
                Rotate = rotate,
                Translate = translate,
                Width = petalWidth,
                Height = petalHeight,
                BaseOpacity = baseOpacity,
                X = x,
                Y = y,
                FallSpeed = 28 + depth * 38 + _rng.NextDouble() * 12,
                WindSpeed = -10 + _rng.NextDouble() * 28,
                SwayPhase = _rng.NextDouble() * Math.PI * 2,
                SwayFrequency = 0.9 + _rng.NextDouble() * 1.1,
                SwayAmplitude = 18 + _rng.NextDouble() * 26,
                Angle = rotate.Angle,
                SpinSpeed = (_rng.Next(2) == 0 ? 1 : -1) * (18 + _rng.NextDouble() * 40),
                FlipPhase = _rng.NextDouble() * Math.PI * 2,
                FlipSpeed = 1.4 + _rng.NextDouble() * 1.9,
                TiltPhase = _rng.NextDouble() * Math.PI * 2,
                TiltSpeed = 1.0 + _rng.NextDouble() * 1.3
            };

            path.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                BurstPetal(petal);
            };

            // Не используем Canvas.SetLeft/SetTop в цикле — двигаем только GPU-трансформом TranslateTransform
            SakuraCanvas.Children.Add(path);
            _petals.Add(petal);
        }

        private void BurstPetal(SakuraPetal petal)
        {
            if (!_petals.Remove(petal)) return;
            SakuraCanvas.Children.Remove(petal.Visual);

            double centerX = petal.X + petal.Width * 0.5;
            double centerY = petal.Y + petal.Height * 0.5;

            int particleCount = _rng.Next(12, 17);
            for (int i = 0; i < particleCount; i++)
            {
                double angle = (Math.PI * 2 * i / particleCount) + (_rng.NextDouble() - 0.5) * 0.45;
                double speed = 55 + _rng.NextDouble() * 110;
                int colorIdx = _rng.Next(PetalDeepColors.Length);
                bool isMiniShard = i % 2 == 0;

                var scale = new ScaleTransform(1, 1);
                var rotate = new RotateTransform(_rng.NextDouble() * 360);
                var translate = new TranslateTransform(centerX, centerY);

                var group = new TransformGroup();
                group.Children.Add(scale);
                group.Children.Add(rotate);
                group.Children.Add(translate);

                UIElement visual;
                if (isMiniShard)
                {
                    double shardH = 6 + _rng.NextDouble() * 5;
                    double shardW = shardH * 0.55;
                    visual = new Path
                    {
                        Data = PetalGeometries[_rng.Next(PetalGeometries.Length)],
                        Stretch = Stretch.Fill,
                        Width = shardW,
                        Height = shardH,
                        Fill = CreateFrozenBrush(PetalDeepColors[colorIdx]),
                        Opacity = 0.95,
                        IsHitTestVisible = false,
                        RenderTransform = group,
                        RenderTransformOrigin = new Point(0.5, 0.5)
                    };
                }
                else
                {
                    double size = 3.5 + _rng.NextDouble() * 4.5;
                    Color sparkle = i % 3 == 0 ? Color.FromRgb(255, 248, 252) : PetalLightColors[colorIdx];
                    visual = new Ellipse
                    {
                        Width = size,
                        Height = size,
                        Fill = CreateFrozenBrush(sparkle),
                        Opacity = 0.95,
                        IsHitTestVisible = false,
                        RenderTransform = group,
                        RenderTransformOrigin = new Point(0.5, 0.5)
                    };
                }

                var particle = new BurstParticle
                {
                    Visual = visual,
                    Scale = scale,
                    Rotate = rotate,
                    Translate = translate,
                    X = centerX,
                    Y = centerY,
                    Vx = Math.Cos(angle) * speed,
                    Vy = Math.Sin(angle) * speed - 18,
                    Angle = rotate.Angle,
                    SpinSpeed = (_rng.Next(2) == 0 ? 1 : -1) * (120 + _rng.NextDouble() * 200),
                    Age = 0,
                    Lifetime = 0.45 + _rng.NextDouble() * 0.28
                };

                SakuraCanvas.Children.Add(visual);
                _particles.Add(particle);
            }
        }

        private void OnSakuraRendering(object? sender, EventArgs e)
        {
            double now = _clock.Elapsed.TotalSeconds;
            double dt = Math.Min(now - _lastFrameTime, 0.05);
            _lastFrameTime = now;
            if (dt <= 0) return;

            double width = SakuraCanvas.ActualWidth > 0 ? SakuraCanvas.ActualWidth : this.Width;
            double height = SakuraCanvas.ActualHeight > 0 ? SakuraCanvas.ActualHeight : this.Height;

            _spawnAccumulator += dt;
            if (_petals.Count < MaxPetals && _spawnAccumulator >= 0.36)
            {
                _spawnAccumulator = 0;
                SpawnPetal();
            }

            // Плавное падение + 3D-поворот и наклон спрайта
            for (int i = _petals.Count - 1; i >= 0; i--)
            {
                var p = _petals[i];
                p.SwayPhase += p.SwayFrequency * dt;
                p.FlipPhase += p.FlipSpeed * dt;
                p.TiltPhase += p.TiltSpeed * dt;

                double sway = Math.Sin(p.SwayPhase);
                p.Y += p.FallSpeed * dt;
                p.X += (p.WindSpeed + sway * p.SwayAmplitude) * dt;
                p.Angle += p.SpinSpeed * dt;

                // 3D-эффект: сжимаем/переворачиваем по X и слегка скашиваем в перспективе
                double cosFlip = Math.Cos(p.FlipPhase);
                double sign = cosFlip >= 0 ? 1.0 : -1.0;
                double scaleX = sign * (0.16 + 0.84 * Math.Abs(cosFlip));
                double scaleY = 0.86 + 0.14 * Math.Sin(p.TiltPhase);

                p.Scale.ScaleX = scaleX;
                p.Scale.ScaleY = scaleY;
                p.Skew.AngleX = Math.Sin(p.FlipPhase) * 14.0;
                p.Rotate.Angle = p.Angle + sway * 16.0;
                p.Translate.X = p.X;
                p.Translate.Y = p.Y;
                p.Visual.Opacity = p.BaseOpacity * (0.78 + 0.22 * Math.Abs(cosFlip));

                if (p.Y > height + 45 || p.X < -90 || p.X > width + 90)
                {
                    SakuraCanvas.Children.Remove(p.Visual);
                    _petals.RemoveAt(i);
                }
            }

            // Частички от нажатия
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var pt = _particles[i];
                pt.Age += dt;

                if (pt.Age >= pt.Lifetime)
                {
                    SakuraCanvas.Children.Remove(pt.Visual);
                    _particles.RemoveAt(i);
                    continue;
                }

                double progress = pt.Age / pt.Lifetime;
                double drag = Math.Pow(0.16, dt);
                pt.Vx *= drag;
                pt.Vy = pt.Vy * drag + 95 * dt;
                pt.X += pt.Vx * dt;
                pt.Y += pt.Vy * dt;
                pt.Angle += pt.SpinSpeed * dt;

                double fade = 1.0 - progress;
                pt.Visual.Opacity = fade * fade;
                double sc = 1.0 - 0.65 * progress;
                pt.Scale.ScaleX = sc;
                pt.Scale.ScaleY = sc;
                pt.Rotate.Angle = pt.Angle;
                pt.Translate.X = pt.X;
                pt.Translate.Y = pt.Y;
            }
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                this.DragMove();
        }

        private void AdminButton_Click(object sender, RoutedEventArgs e)
        {
            AdminWindow adminWindow = new AdminWindow(_currentUser);
            WindowTransitionHelper.SwitchWindow(this, adminWindow);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            WindowTransitionHelper.CloseWithFade(this, shutdownApp: true);
        }

        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            GameWindow gameWindow = new GameWindow(_currentUser);
            WindowTransitionHelper.SwitchWindow(this, gameWindow);
        }

        private void SupportButton_Click(object sender, RoutedEventArgs e)
        {
            PlayerWindow supportWindow = new PlayerWindow(_currentUser);
            WindowTransitionHelper.SwitchWindow(this, supportWindow);
        }

        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            MainWindow loginWindow = new MainWindow();
            WindowTransitionHelper.SwitchWindow(this, loginWindow);
        }
    }
}
