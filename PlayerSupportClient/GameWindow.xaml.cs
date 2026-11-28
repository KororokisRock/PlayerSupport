using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using PlayerSupportClient.Models;
using PlayerSupportClient.Services;

namespace PlayerSupportClient
{
    public partial class GameWindow : Window
    {
        private readonly UserDto _currentUser;
        private readonly Random _rng = new();
        private readonly Stopwatch _clock = new();

        private const double GameWidth = 556;
        private const double GameHeight = 664;

        // Физика персонажа
        private const double PlayerWidth = 42;
        private const double PlayerHeight = 54;
        private const double Gravity = 1520;
        private const double MoveSpeed = 310;
        private const double MoveAccel = 2600;
        private const double JumpVelocity = -620;
        private const double DoubleJumpVelocity = -565;
        private const double SpringVelocity = -920;

        private double _playerX;
        private double _playerY;
        private double _playerVx;
        private double _playerVy;
        private bool _isGrounded;
        private int _jumpsRemaining;
        private double _coyoteTimer;
        private double _jumpBufferTimer;
        private bool _facingRight = true;

        // Управление
        private bool _leftHeld;
        private bool _rightHeld;
        private bool _hasMovedOnce;

        // Камера и счёт
        private double _cameraY;
        private double _startY;
        private int _currentHeightMeters;
        private int _bestHeightMeters;
        private double _highestPlatformY;

        // Анимация героини
        private Image _playerImage = null!;
        private ScaleTransform _playerScale = null!;
        private TranslateTransform _playerTranslate = null!;
        private WriteableBitmap[] _playerFrames = null!; // 0=Idle, 1=Run1, 2=Run2, 3=Jump
        private double _animTimer;
        private double _squashX = 1.0;
        private double _squashY = 1.0;

        // Игровые объекты
        private readonly List<PlatformObj> _platforms = new();
        private readonly List<FallingHazard> _fallingHazards = new();
        private readonly List<PatrolHazard> _patrolHazards = new();
        private readonly List<GameParticle> _particles = new();
        private readonly List<ParallaxElement> _parallaxItems = new();

        private double _lastFrameTime;
        private double _fallingSpawnTimer;
        private double _damageLockTimer;
        private bool _isRunning;

        private static readonly Brush OutlineBrush = FreezeBrush(Color.FromRgb(30, 22, 36));
        private static readonly Brush HazardRedFill = FreezeBrush(Color.FromRgb(255, 42, 85));
        private static readonly Brush HazardGlowFill = FreezeBrush(Color.FromArgb(90, 255, 42, 85));
        private static readonly DropShadowEffect HazardGlow = CreateHazardGlow();

        private sealed class PlatformObj
        {
            public UIElement Visual { get; init; } = null!;
            public TranslateTransform Translate { get; init; } = null!;
            public double X { get; set; }
            public double Y { get; set; }
            public double Width { get; init; }
            public double Height { get; init; }
            public bool IsMoving { get; init; }
            public double MoveSpeed { get; set; }
            public double MinX { get; init; }
            public double MaxX { get; init; }
            // Опциональные шипы на платформе (на них нельзя наступать)
            public bool HasSpikes { get; init; }
            public double SpikeOffsetX { get; init; }
            public double SpikeWidth { get; init; }
            // Опциональная пружинка-батут
            public bool HasSpring { get; init; }
            public double SpringOffsetX { get; init; }
            public double SpringWidth { get; init; }
        }

        private sealed class FallingHazard
        {
            public UIElement WarningVisual { get; init; } = null!;
            public UIElement HazardVisual { get; init; } = null!;
            public TranslateTransform WarningTranslate { get; init; } = null!;
            public TranslateTransform HazardTranslate { get; init; } = null!;
            public RotateTransform HazardRotate { get; init; } = null!;
            public double X { get; set; }
            public double WorldY { get; set; }
            public double Speed { get; set; }
            public double WarningTimer { get; set; }
            public bool IsFalling { get; set; }
            public double Angle { get; set; }
            public double Size { get; init; }
        }

        private sealed class PatrolHazard
        {
            public UIElement Visual { get; init; } = null!;
            public TranslateTransform Translate { get; init; } = null!;
            public double X { get; set; }
            public double WorldY { get; set; }
            public double Speed { get; set; }
            public double MinX { get; init; }
            public double MaxX { get; init; }
            public double Size { get; init; }
            public double PulsePhase { get; set; }
        }

        private sealed class GameParticle
        {
            public UIElement Visual { get; init; } = null!;
            public ScaleTransform Scale { get; init; } = null!;
            public TranslateTransform Translate { get; init; } = null!;
            public double X { get; set; }
            public double WorldY { get; set; }
            public double Vx { get; set; }
            public double Vy { get; set; }
            public double Age { get; set; }
            public double Lifetime { get; set; }
        }

        private sealed class ParallaxElement
        {
            public UIElement Visual { get; init; } = null!;
            public TranslateTransform Translate { get; init; } = null!;
            public double BaseX { get; set; }
            public double BaseY { get; set; }
            public double Factor { get; init; }
            public double DriftSpeed { get; init; }
            public double Width { get; init; }
        }

        private static Brush FreezeBrush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static DropShadowEffect CreateHazardGlow()
        {
            var eff = new DropShadowEffect
            {
                Color = Color.FromRgb(255, 30, 75),
                BlurRadius = 12,
                ShadowDepth = 0,
                Opacity = 0.85
            };
            eff.Freeze();
            return eff;
        }

        public GameWindow(UserDto user)
        {
            InitializeComponent();
            _currentUser = user;

            _playerFrames = BuildAnimeGirlSprites();

            this.Loaded += GameWindow_Loaded;
            this.Closed += GameWindow_Closed;
        }

        private void GameWindow_Loaded(object sender, RoutedEventArgs e)
        {
            BuildParallaxBackground();
            ResetGame();

            _isRunning = true;
            _clock.Restart();
            _lastFrameTime = _clock.Elapsed.TotalSeconds;
            CompositionTarget.Rendering += OnGameRendering;
            this.Focus();
        }

        private void GameWindow_Closed(object? sender, EventArgs e)
        {
            _isRunning = false;
            CompositionTarget.Rendering -= OnGameRendering;
            _clock.Stop();
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                this.DragMove();
        }

        private void BackToLauncher_Click(object sender, RoutedEventArgs e)
        {
            _isRunning = false;
            CompositionTarget.Rendering -= OnGameRendering;
            GameLauncherWindow launcher = new GameLauncherWindow(_currentUser);
            WindowTransitionHelper.SwitchWindow(this, launcher);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            _isRunning = false;
            CompositionTarget.Rendering -= OnGameRendering;
            WindowTransitionHelper.CloseWithFade(this, shutdownApp: true);
        }

        // --- ВВОД С КЛАВИАТУРЫ ---

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Left || e.Key == Key.A)
            {
                _leftHeld = true;
            }
            else if (e.Key == Key.Right || e.Key == Key.D)
            {
                _rightHeld = true;
            }
            else if ((e.Key == Key.Up || e.Key == Key.Space || e.Key == Key.W) && !e.IsRepeat)
            {
                _jumpBufferTimer = 0.11;
                if (!_hasMovedOnce)
                {
                    _hasMovedOnce = true;
                    ControlsHint.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(400)));
                }
            }
            else if (e.Key == Key.Escape)
            {
                BackToLauncher_Click(this, new RoutedEventArgs());
            }
        }

        private void Window_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Left || e.Key == Key.A) _leftHeld = false;
            else if (e.Key == Key.Right || e.Key == Key.D) _rightHeld = false;
        }

        // --- ПИКСЕЛЬНЫЙ ПЕЙЗАЖ НА ФОНЕ (НЕЖНЫЕ ПРИГЛУШЁННЫЕ ТОНА) ---

        private void BuildParallaxBackground()
        {
            ParallaxCanvas.Children.Clear();
            _parallaxItems.Clear();

            // Мягкие далёкие пиксельные горы у подножия
            AddPixelMountain(0, 490, 260, 180, Color.FromArgb(115, 212, 198, 224), 0.12);
            AddPixelMountain(190, 515, 290, 160, Color.FromArgb(105, 226, 204, 222), 0.15);
            AddPixelMountain(370, 480, 230, 190, Color.FromArgb(115, 206, 194, 222), 0.12);

            // Нежные пиксельные облачка на разной высоте
            for (int i = 0; i < 9; i++)
            {
                double cx = _rng.NextDouble() * GameWidth;
                double cy = i * 78 + _rng.NextDouble() * 30;
                double w = 54 + _rng.NextDouble() * 44;
                double h = 18 + _rng.NextDouble() * 10;

                var cloud = new Grid { Width = w, Height = h + 10 };
                cloud.Children.Add(new Rectangle
                {
                    Width = w,
                    Height = h,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Fill = FreezeBrush(Color.FromArgb(135, 255, 255, 255))
                });
                cloud.Children.Add(new Rectangle
                {
                    Width = w * 0.58,
                    Height = h * 0.85,
                    VerticalAlignment = VerticalAlignment.Top,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Fill = FreezeBrush(Color.FromArgb(150, 255, 252, 255))
                });

                var tr = new TranslateTransform(cx, cy);
                cloud.RenderTransform = tr;
                ParallaxCanvas.Children.Add(cloud);

                _parallaxItems.Add(new ParallaxElement
                {
                    Visual = cloud,
                    Translate = tr,
                    BaseX = cx,
                    BaseY = cy,
                    Factor = 0.18 + _rng.NextDouble() * 0.18,
                    DriftSpeed = 4 + _rng.NextDouble() * 8,
                    Width = w
                });
            }

            // Мягкие пиксельные звёздочки-точки
            for (int i = 0; i < 16; i++)
            {
                double sx = _rng.NextDouble() * GameWidth;
                double sy = _rng.NextDouble() * GameHeight;
                var star = new Rectangle
                {
                    Width = 4,
                    Height = 4,
                    Fill = FreezeBrush(Color.FromArgb(120, 255, 255, 255))
                };
                var tr = new TranslateTransform(sx, sy);
                star.RenderTransform = tr;
                ParallaxCanvas.Children.Add(star);

                _parallaxItems.Add(new ParallaxElement
                {
                    Visual = star,
                    Translate = tr,
                    BaseX = sx,
                    BaseY = sy,
                    Factor = 0.08,
                    DriftSpeed = 0,
                    Width = 4
                });
            }
        }

        private void AddPixelMountain(double x, double y, double width, double height, Color color, double factor)
        {
            var mountain = new Grid { Width = width, Height = height };
            int steps = 7;
            var brush = FreezeBrush(color);
            for (int i = 0; i < steps; i++)
            {
                double ratio = (double)(i + 1) / steps;
                double stepW = width * ratio;
                double stepH = height / steps + 1;
                mountain.Children.Add(new Rectangle
                {
                    Width = stepW,
                    Height = stepH,
                    Fill = brush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, i * (height / steps), 0, 0)
                });
            }

            var tr = new TranslateTransform(x, y);
            mountain.RenderTransform = tr;
            ParallaxCanvas.Children.Add(mountain);
            _parallaxItems.Add(new ParallaxElement
            {
                Visual = mountain,
                Translate = tr,
                BaseX = x,
                BaseY = y,
                Factor = factor,
                DriftSpeed = 0,
                Width = width
            });
        }

        // --- СТАРТ / ПЕРЕЗАПУСК ИГРЫ ---

        private void ResetGame()
        {
            GameCanvas.Children.Clear();
            _platforms.Clear();
            _fallingHazards.Clear();
            _patrolHazards.Clear();
            _particles.Clear();

            _cameraY = 0;
            _startY = GameHeight - 115;
            _playerX = GameWidth / 2.0 - PlayerWidth / 2.0;
            _playerY = _startY;
            _playerVx = 0;
            _playerVy = 0;
            _isGrounded = true;
            _jumpsRemaining = 2;
            _coyoteTimer = 0;
            _jumpBufferTimer = 0;
            _facingRight = true;
            _squashX = 1;
            _squashY = 1;
            _currentHeightMeters = 0;
            _fallingSpawnTimer = 2.6;

            HeightText.Text = "Высота: 0 м";
            BestHeightText.Text = $"Рекорд: {_bestHeightMeters} м";

            // Стартовая широкая безопасная платформа
            AddPlatform(GameWidth / 2.0 - 115, _startY + PlayerHeight, 230, isMoving: false, allowHazard: false, allowSpring: false);
            _highestPlatformY = _startY + PlayerHeight;

            // Генерируем первые этажи вверх
            while (_highestPlatformY > _cameraY - 400)
            {
                GenerateNextPlatform();
            }

            // Создаём визуал героини поверх платформ
            _playerScale = new ScaleTransform(1, 1);
            _playerTranslate = new TranslateTransform(_playerX, _playerY);
            var group = new TransformGroup();
            group.Children.Add(_playerScale);
            group.Children.Add(_playerTranslate);

            _playerImage = new Image
            {
                Source = _playerFrames[0],
                Width = PlayerWidth,
                Height = PlayerHeight,
                Stretch = Stretch.Uniform,
                RenderTransform = group,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            RenderOptions.SetBitmapScalingMode(_playerImage, BitmapScalingMode.NearestNeighbor);
            Panel.SetZIndex(_playerImage, 20);
            GameCanvas.Children.Add(_playerImage);
        }

        // --- ПРОЦЕДУРНАЯ ГЕНЕРАЦИЯ ПЛАТФОРМ И ПРЕПЯТСТВИЙ ---

        private void GenerateNextPlatform()
        {
            double heightMeters = Math.Max(0, (_startY - _highestPlatformY) / 14.0);
            double verticalGap = 78 + _rng.NextDouble() * 34; // всегда достижимо обычным или двойным прыжком
            double nextY = _highestPlatformY - verticalGap;

            double platWidth = Math.Max(82, 138 - heightMeters * 0.45) + _rng.NextDouble() * 28;
            double x = 22 + _rng.NextDouble() * (GameWidth - platWidth - 44);

            bool isMoving = heightMeters > 10 && _rng.NextDouble() < Math.Min(0.35, 0.14 + heightMeters * 0.004);
            bool allowHazard = heightMeters > 4 && !isMoving && platWidth >= 108 && _rng.NextDouble() < Math.Min(0.38, 0.16 + heightMeters * 0.004);
            bool allowSpring = !allowHazard && _rng.NextDouble() < 0.13;

            AddPlatform(x, nextY, platWidth, isMoving, allowHazard, allowSpring);

            // Иногда добавляем парящую красную помеху между платформами (на высоте > 18 м)
            if (heightMeters > 18 && _rng.NextDouble() < 0.18)
            {
                SpawnPatrolHazard(nextY - verticalGap * 0.48);
            }

            _highestPlatformY = nextY;
        }

        private void AddPlatform(double x, double worldY, double width, bool isMoving, bool allowHazard, bool allowSpring)
        {
            const double platHeight = 20;
            var container = new Canvas { Width = width, Height = platHeight + 18 };

            // Основная розовая платформа с чёткой чёрной обводкой и пиксельным бликом
            var baseRect = new Border
            {
                Width = width,
                Height = platHeight,
                Background = isMoving ? FreezeBrush(Color.FromRgb(236, 152, 206)) : FreezeBrush(Color.FromRgb(255, 146, 182)),
                BorderBrush = OutlineBrush,
                BorderThickness = new Thickness(2.5),
                CornerRadius = new CornerRadius(5)
            };

            var topHighlight = new Rectangle
            {
                Width = Math.Max(4, width - 8),
                Height = 4,
                Fill = FreezeBrush(Color.FromRgb(255, 214, 230))
            };
            Canvas.SetLeft(topHighlight, 4);
            Canvas.SetTop(topHighlight, 18 + 3);

            Canvas.SetTop(baseRect, 18);
            container.Children.Add(baseRect);
            container.Children.Add(topHighlight);

            bool hasSpikes = false;
            double spikeOffsetX = 0;
            double spikeWidth = 28;

            if (allowHazard)
            {
                hasSpikes = true;
                bool placeRight = _rng.Next(2) == 0;
                spikeOffsetX = placeRight ? width - spikeWidth - 8 : 8;

                var spikeCanvas = new Canvas { Width = spikeWidth, Height = 16, Effect = HazardGlow };
                for (int i = 0; i < 3; i++)
                {
                    var spike = new Polygon
                    {
                        Points = new PointCollection
                        {
                            new Point(i * 9, 16),
                            new Point(i * 9 + 4.5, 2),
                            new Point(i * 9 + 9, 16)
                        },
                        Fill = HazardRedFill,
                        Stroke = OutlineBrush,
                        StrokeThickness = 1.8
                    };
                    spikeCanvas.Children.Add(spike);
                }

                Canvas.SetLeft(spikeCanvas, spikeOffsetX);
                Canvas.SetTop(spikeCanvas, 4);
                container.Children.Add(spikeCanvas);
            }

            bool hasSpring = false;
            double springOffsetX = 0;
            double springWidth = 24;

            if (allowSpring)
            {
                hasSpring = true;
                springOffsetX = width / 2.0 - springWidth / 2.0;
                var springPad = new Border
                {
                    Width = springWidth,
                    Height = 10,
                    Background = FreezeBrush(Color.FromRgb(255, 224, 112)),
                    BorderBrush = OutlineBrush,
                    BorderThickness = new Thickness(2),
                    CornerRadius = new CornerRadius(3)
                };
                Canvas.SetLeft(springPad, springOffsetX);
                Canvas.SetTop(springPad, 9);
                container.Children.Add(springPad);
            }

            var tr = new TranslateTransform(x, worldY - _cameraY - 18);
            container.RenderTransform = tr;
            Panel.SetZIndex(container, 5);
            GameCanvas.Children.Add(container);

            _platforms.Add(new PlatformObj
            {
                Visual = container,
                Translate = tr,
                X = x,
                Y = worldY,
                Width = width,
                Height = platHeight,
                IsMoving = isMoving,
                MoveSpeed = isMoving ? ((_rng.Next(2) == 0 ? 1 : -1) * (55 + _rng.NextDouble() * 45)) : 0,
                MinX = 16,
                MaxX = GameWidth - width - 16,
                HasSpikes = hasSpikes,
                SpikeOffsetX = spikeOffsetX,
                SpikeWidth = spikeWidth,
                HasSpring = hasSpring,
                SpringOffsetX = springOffsetX,
                SpringWidth = springWidth
            });
        }

        private void SpawnPatrolHazard(double worldY)
        {
            const double size = 24;
            double startX = 40 + _rng.NextDouble() * (GameWidth - 100);

            var grid = new Grid { Width = size, Height = size, Effect = HazardGlow };
            var diamond = new Polygon
            {
                Points = new PointCollection
                {
                    new Point(size / 2, 0),
                    new Point(size, size / 2),
                    new Point(size / 2, size),
                    new Point(0, size / 2)
                },
                Fill = HazardRedFill,
                Stroke = OutlineBrush,
                StrokeThickness = 2.2
            };
            var core = new Rectangle
            {
                Width = 6,
                Height = 6,
                Fill = FreezeBrush(Color.FromRgb(255, 220, 230))
            };
            grid.Children.Add(diamond);
            grid.Children.Add(core);

            var tr = new TranslateTransform(startX, worldY - _cameraY);
            grid.RenderTransform = tr;
            Panel.SetZIndex(grid, 12);
            GameCanvas.Children.Add(grid);

            _patrolHazards.Add(new PatrolHazard
            {
                Visual = grid,
                Translate = tr,
                X = startX,
                WorldY = worldY,
                Speed = (_rng.Next(2) == 0 ? 1 : -1) * (80 + _rng.NextDouble() * 50),
                MinX = 24,
                MaxX = GameWidth - size - 24,
                Size = size,
                PulsePhase = _rng.NextDouble() * Math.PI * 2
            });
        }

        private void SpawnFallingHazard()
        {
            const double size = 24;
            // Ставим недалеко от игрока, но с предупреждением заранее
            double x = Math.Clamp(_playerX + (_rng.NextDouble() - 0.5) * 220, 24, GameWidth - size - 24);

            // Предупреждающий красный маркер сверху экрана
            var warnBorder = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Background = HazardRedFill,
                BorderBrush = OutlineBrush,
                BorderThickness = new Thickness(2),
                Effect = HazardGlow,
                Child = new TextBlock
                {
                    Text = "!",
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.ExtraBold,
                    FontSize = 14,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            var warnTr = new TranslateTransform(x, 10);
            warnBorder.RenderTransform = warnTr;
            Panel.SetZIndex(warnBorder, 25);
            GameCanvas.Children.Add(warnBorder);

            // Падающий красный шипастый шар с чёрной обводкой и свечением
            var rot = new RotateTransform(0);
            var hazTr = new TranslateTransform(x, -40);
            var hazGroup = new TransformGroup();
            hazGroup.Children.Add(rot);
            hazGroup.Children.Add(hazTr);

            var hazGrid = new Grid
            {
                Width = size,
                Height = size,
                Visibility = Visibility.Collapsed,
                Effect = HazardGlow,
                RenderTransform = hazGroup,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            hazGrid.Children.Add(new Polygon
            {
                Points = new PointCollection
                {
                    new Point(12, 0), new Point(16, 7), new Point(24, 6), new Point(19, 13),
                    new Point(22, 22), new Point(12, 18), new Point(2, 22), new Point(5, 13),
                    new Point(0, 6), new Point(8, 7)
                },
                Fill = HazardRedFill,
                Stroke = OutlineBrush,
                StrokeThickness = 2
            });
            hazGrid.Children.Add(new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = FreezeBrush(Color.FromRgb(255, 235, 240))
            });
            Panel.SetZIndex(hazGrid, 15);
            GameCanvas.Children.Add(hazGrid);

            _fallingHazards.Add(new FallingHazard
            {
                WarningVisual = warnBorder,
                HazardVisual = hazGrid,
                WarningTranslate = warnTr,
                HazardTranslate = hazTr,
                HazardRotate = rot,
                X = x,
                WorldY = _cameraY - 30,
                Speed = 270 + Math.Min(180, _currentHeightMeters * 2.5),
                WarningTimer = 0.72,
                IsFalling = false,
                Size = size
            });
        }

        // --- ЧАСТИЧКИ И ЭФФЕКТЫ ---

        private void SpawnParticles(double x, double worldY, int count, Color color, bool isRing = false)
        {
            for (int i = 0; i < count; i++)
            {
                double angle = isRing
                    ? (Math.PI * 2 * i / count)
                    : (-Math.PI * _rng.NextDouble());
                double speed = isRing ? (75 + _rng.NextDouble() * 45) : (40 + _rng.NextDouble() * 90);
                double size = 5 + _rng.NextDouble() * 4;

                var sc = new ScaleTransform(1, 1);
                var tr = new TranslateTransform(x, worldY - _cameraY);
                var grp = new TransformGroup();
                grp.Children.Add(sc);
                grp.Children.Add(tr);

                var rect = new Rectangle
                {
                    Width = size,
                    Height = size,
                    Fill = FreezeBrush(color),
                    Stroke = OutlineBrush,
                    StrokeThickness = 1,
                    RenderTransform = grp,
                    RenderTransformOrigin = new Point(0.5, 0.5)
                };
                Panel.SetZIndex(rect, 18);
                GameCanvas.Children.Add(rect);

                _particles.Add(new GameParticle
                {
                    Visual = rect,
                    Scale = sc,
                    Translate = tr,
                    X = x,
                    WorldY = worldY,
                    Vx = Math.Cos(angle) * speed,
                    Vy = Math.Sin(angle) * speed - (isRing ? 10 : 30),
                    Age = 0,
                    Lifetime = 0.35 + _rng.NextDouble() * 0.20
                });
            }
        }

        private void TriggerDamageAndRestart()
        {
            if (_damageLockTimer > 0) return;
            _damageLockTimer = 0.38;

            // Нежно-розовая вспышка экрана
            var flashAnim = new DoubleAnimationUsingKeyFrames();
            flashAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.75, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70))));
            flashAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(360))));
            DamageFlashOverlay.BeginAnimation(OpacityProperty, flashAnim);

            ResetGame();
        }

        // --- ГЛАВНЫЙ ИГРОВОЙ ЦИКЛ (60-144 FPS VSYNC) ---

        private void OnGameRendering(object? sender, EventArgs e)
        {
            if (!_isRunning) return;

            double now = _clock.Elapsed.TotalSeconds;
            double dt = Math.Min(now - _lastFrameTime, 0.04);
            _lastFrameTime = now;
            if (dt <= 0) return;

            if (_damageLockTimer > 0) _damageLockTimer -= dt;

            // 1. Горизонтальное управление
            double targetVx = 0;
            if (_leftHeld && !_rightHeld)
            {
                targetVx = -MoveSpeed;
                _facingRight = false;
            }
            else if (_rightHeld && !_leftHeld)
            {
                targetVx = MoveSpeed;
                _facingRight = true;
            }

            double deltaVx = targetVx - _playerVx;
            double maxStep = MoveAccel * dt;
            _playerVx += Math.Clamp(deltaVx, -maxStep, maxStep);

            // 2. Таймеры прыжка (Coyote + Jump Buffer + Двойной прыжок)
            if (_isGrounded) _coyoteTimer = 0.09;
            else if (_coyoteTimer > 0) _coyoteTimer -= dt;

            if (_jumpBufferTimer > 0) _jumpBufferTimer -= dt;

            if (_jumpBufferTimer > 0)
            {
                if (_coyoteTimer > 0)
                {
                    _playerVy = JumpVelocity;
                    _isGrounded = false;
                    _coyoteTimer = 0;
                    _jumpsRemaining = 1;
                    _jumpBufferTimer = 0;
                    _squashX = 0.82;
                    _squashY = 1.22;
                    SpawnParticles(_playerX + PlayerWidth / 2, _playerY + PlayerHeight, 6, Color.FromRgb(255, 182, 206));
                }
                else if (_jumpsRemaining > 0)
                {
                    _playerVy = DoubleJumpVelocity;
                    _jumpsRemaining--;
                    _jumpBufferTimer = 0;
                    _squashX = 0.78;
                    _squashY = 1.26;
                    SpawnParticles(_playerX + PlayerWidth / 2, _playerY + PlayerHeight - 6, 10, Color.FromRgb(255, 224, 240), isRing: true);
                }
            }

            // 3. Гравитация и перемещение
            double prevBottom = _playerY + PlayerHeight;
            _playerVy += Gravity * dt;
            if (_playerVy > 880) _playerVy = 880;

            _playerX += _playerVx * dt;
            _playerY += _playerVy * dt;

            // Мягкие границы по бокам окна
            if (_playerX < 6)
            {
                _playerX = 6;
                if (_playerVx < 0) _playerVx = 0;
            }
            else if (_playerX + PlayerWidth > GameWidth - 6)
            {
                _playerX = GameWidth - 6 - PlayerWidth;
                if (_playerVx > 0) _playerVx = 0;
            }

            // 4. Движение платформ и проверка приземления / шипов / батутов
            bool landedThisFrame = false;
            double footLeft = _playerX + 8;
            double footRight = _playerX + PlayerWidth - 8;
            double currBottom = _playerY + PlayerHeight;

            for (int i = _platforms.Count - 1; i >= 0; i--)
            {
                var p = _platforms[i];
                if (p.IsMoving)
                {
                    double oldX = p.X;
                    p.X += p.MoveSpeed * dt;
                    if (p.X < p.MinX) { p.X = p.MinX; p.MoveSpeed = Math.Abs(p.MoveSpeed); }
                    if (p.X > p.MaxX) { p.X = p.MaxX; p.MoveSpeed = -Math.Abs(p.MoveSpeed); }

                    // Если героиня стоит на движущейся платформе, везём её вместе с платформой
                    if (_isGrounded && Math.Abs(prevBottom - p.Y) < 4 && footRight > oldX && footLeft < oldX + p.Width)
                    {
                        _playerX += (p.X - oldX);
                    }
                }

                // Проверка приземления сверху (one-way platform)
                if (_playerVy >= 0 && prevBottom <= p.Y + 8 && currBottom >= p.Y &&
                    footRight > p.X + 2 && footLeft < p.X + p.Width - 2)
                {
                    // Проверка шипов на платформе
                    if (p.HasSpikes)
                    {
                        double spikeL = p.X + p.SpikeOffsetX + 2;
                        double spikeR = p.X + p.SpikeOffsetX + p.SpikeWidth - 2;
                        if (footRight > spikeL && footLeft < spikeR)
                        {
                            TriggerDamageAndRestart();
                            return;
                        }
                    }

                    // Проверка пружинки-батута
                    if (p.HasSpring)
                    {
                        double sprL = p.X + p.SpringOffsetX - 4;
                        double sprR = p.X + p.SpringOffsetX + p.SpringWidth + 4;
                        if (footRight > sprL && footLeft < sprR)
                        {
                            _playerY = p.Y - PlayerHeight;
                            _playerVy = SpringVelocity;
                            _isGrounded = false;
                            _jumpsRemaining = 1;
                            _squashX = 0.72;
                            _squashY = 1.32;
                            SpawnParticles(_playerX + PlayerWidth / 2, p.Y, 12, Color.FromRgb(255, 226, 120), isRing: true);
                            continue;
                        }
                    }

                    if (!_isGrounded && _playerVy > 220)
                    {
                        _squashX = 1.20;
                        _squashY = 0.84;
                        SpawnParticles(_playerX + PlayerWidth / 2, p.Y, 5, Color.FromRgb(255, 188, 212));
                    }

                    _playerY = p.Y - PlayerHeight;
                    _playerVy = 0;
                    _isGrounded = true;
                    _jumpsRemaining = 2;
                    landedThisFrame = true;
                }

                // Удаляем ушедшие далеко вниз платформы
                if (p.Y - _cameraY > GameHeight + 120)
                {
                    GameCanvas.Children.Remove(p.Visual);
                    _platforms.RemoveAt(i);
                }
            }

            if (!landedThisFrame && _playerVy != 0)
            {
                _isGrounded = false;
            }

            // 5. Камера плавно едет вверх
            double desiredCameraY = _playerY - GameHeight * 0.42;
            if (desiredCameraY < _cameraY)
            {
                _cameraY += (desiredCameraY - _cameraY) * Math.Min(1.0, dt * 8.5);
            }

            // Подсчёт высоты и рекорда
            int meters = Math.Max(0, (int)((_startY - _playerY) / 14.0));
            if (meters > _currentHeightMeters)
            {
                _currentHeightMeters = meters;
                HeightText.Text = $"Высота: {_currentHeightMeters} м";
                if (_currentHeightMeters > _bestHeightMeters)
                {
                    _bestHeightMeters = _currentHeightMeters;
                    BestHeightText.Text = $"Рекорд: {_bestHeightMeters} м";
                }
            }

            // Процедурно достраиваем этажи вверх
            while (_highestPlatformY > _cameraY - 380)
            {
                GenerateNextPlatform();
            }

            // Падение за нижнюю границу -> нежно-розовая вспышка и рестарт
            if (_playerY - _cameraY > GameHeight + 40)
            {
                TriggerDamageAndRestart();
                return;
            }

            // 6. Спавн и обновление падающих препятствий
            if (_currentHeightMeters >= 6)
            {
                _fallingSpawnTimer -= dt;
                if (_fallingSpawnTimer <= 0)
                {
                    SpawnFallingHazard();
                    _fallingSpawnTimer = Math.Max(1.6, 3.6 - _currentHeightMeters * 0.025) + _rng.NextDouble() * 1.1;
                }
            }

            Rect playerHitbox = new Rect(_playerX + 10, _playerY + 10, PlayerWidth - 20, PlayerHeight - 14);

            for (int i = _fallingHazards.Count - 1; i >= 0; i--)
            {
                var h = _fallingHazards[i];
                if (!h.IsFalling)
                {
                    h.WarningTimer -= dt;
                    h.WarningVisual.Opacity = 0.55 + 0.45 * Math.Abs(Math.Sin(now * 16));
                    if (h.WarningTimer <= 0)
                    {
                        h.IsFalling = true;
                        h.WorldY = _cameraY - h.Size;
                        h.WarningVisual.Visibility = Visibility.Collapsed;
                        h.HazardVisual.Visibility = Visibility.Visible;
                    }
                }
                else
                {
                    h.WorldY += h.Speed * dt;
                    h.Angle += 240 * dt;
                    h.HazardRotate.Angle = h.Angle;
                    h.HazardTranslate.X = h.X;
                    h.HazardTranslate.Y = h.WorldY - _cameraY;

                    Rect hBox = new Rect(h.X + 4, h.WorldY + 4, h.Size - 8, h.Size - 8);
                    if (playerHitbox.IntersectsWith(hBox))
                    {
                        TriggerDamageAndRestart();
                        return;
                    }

                    if (h.WorldY - _cameraY > GameHeight + 60)
                    {
                        GameCanvas.Children.Remove(h.WarningVisual);
                        GameCanvas.Children.Remove(h.HazardVisual);
                        _fallingHazards.RemoveAt(i);
                    }
                }
            }

            // 7. Обновление летающих красных помех
            for (int i = _patrolHazards.Count - 1; i >= 0; i--)
            {
                var ph = _patrolHazards[i];
                ph.X += ph.Speed * dt;
                if (ph.X < ph.MinX) { ph.X = ph.MinX; ph.Speed = Math.Abs(ph.Speed); }
                if (ph.X > ph.MaxX) { ph.X = ph.MaxX; ph.Speed = -Math.Abs(ph.Speed); }

                ph.PulsePhase += dt * 5.0;
                double bobY = Math.Sin(ph.PulsePhase) * 4.5;
                ph.Translate.X = ph.X;
                ph.Translate.Y = ph.WorldY + bobY - _cameraY;

                Rect phBox = new Rect(ph.X + 4, ph.WorldY + bobY + 4, ph.Size - 8, ph.Size - 8);
                if (playerHitbox.IntersectsWith(phBox))
                {
                    TriggerDamageAndRestart();
                    return;
                }

                if (ph.WorldY - _cameraY > GameHeight + 100)
                {
                    GameCanvas.Children.Remove(ph.Visual);
                    _patrolHazards.RemoveAt(i);
                }
            }

            // 8. Обновление позиций платформ и частиц
            foreach (var p in _platforms)
            {
                p.Translate.X = p.X;
                p.Translate.Y = p.Y - _cameraY - 18;
            }

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var pt = _particles[i];
                pt.Age += dt;
                if (pt.Age >= pt.Lifetime)
                {
                    GameCanvas.Children.Remove(pt.Visual);
                    _particles.RemoveAt(i);
                    continue;
                }
                double progress = pt.Age / pt.Lifetime;
                pt.X += pt.Vx * dt;
                pt.WorldY += pt.Vy * dt;
                pt.Vy += 260 * dt;
                pt.Visual.Opacity = 1.0 - progress;
                double sc = 1.0 - 0.55 * progress;
                pt.Scale.ScaleX = sc;
                pt.Scale.ScaleY = sc;
                pt.Translate.X = pt.X;
                pt.Translate.Y = pt.WorldY - _cameraY;
            }

            // 9. Параллакс фона
            foreach (var bg in _parallaxItems)
            {
                bg.BaseX += bg.DriftSpeed * dt;
                if (bg.DriftSpeed > 0 && bg.BaseX > GameWidth + 20)
                    bg.BaseX = -bg.Width - 10;

                double screenY = (bg.BaseY - _cameraY * bg.Factor) % (GameHeight + 90);
                if (screenY < -60) screenY += GameHeight + 90;
                bg.Translate.X = bg.BaseX;
                bg.Translate.Y = screenY;
            }

            // 10. Обновление спрайта героини и squash/stretch
            _squashX += (1.0 - _squashX) * Math.Min(1.0, dt * 14);
            _squashY += (1.0 - _squashY) * Math.Min(1.0, dt * 14);

            if (!_isGrounded)
            {
                _playerImage.Source = _playerFrames[3];
            }
            else if (Math.Abs(_playerVx) > 25)
            {
                _animTimer += dt * 10;
                _playerImage.Source = ((int)_animTimer % 2 == 0) ? _playerFrames[1] : _playerFrames[2];
            }
            else
            {
                _playerImage.Source = _playerFrames[0];
            }

            _playerScale.ScaleX = (_facingRight ? 1.0 : -1.0) * _squashX;
            _playerScale.ScaleY = _squashY;
            _playerTranslate.X = _playerX;
            _playerTranslate.Y = _playerY;
            _playerTranslate.Y = _playerY - _cameraY;
        }

        // --- ПРОЦЕДУРНЫЙ ПИКСЕЛЬ-АРТ АНИМЕ-ДЕВУШКИ (16x20 с чёрной обводкой) ---

        private static WriteableBitmap[] BuildAnimeGirlSprites()
        {
            // Палитра:
            // . = прозрачный, K = чёрная обводка, H = розовые волосы, L = светлый блик волос,
            // B = бантик, S = кожа, E = глаза, W = белая блузка, P = розовая юбка, G = гетры/туфли
            string[] idle =
            {
                ".....KKKKKK.....",
                "...KKHHHHHHKK...",
                "..KHHLLLLLLHHK..",
                ".KBHHHHHHHHHHBK.",
                ".KHHHSSSSSSHHHK.",
                ".KHHSSESSESSHHK.",
                ".KHHSSESSESSHHK.",
                ".KHHSSSSSSSSHHK.",
                ".KHHHKWWWWKHHHK.",
                "..KHKWWWWWWKHK..",
                "..KKKWWWWWWKKK..",
                "...KWWBBBBWWK...",
                "..KPPPPPPPPPPK..",
                "..KPPPPPPPPPPK..",
                "...KKKKKKKKKK...",
                "....KSSKKSSK....",
                "....KWWKKWWK....",
                "....KWWKKWWK....",
                "....KGGKKGGK....",
                "....KKKKKKKK...."
            };

            string[] run1 =
            {
                ".....KKKKKK.....",
                "...KKHHHHHHKK...",
                "..KHHLLLLLLHHK..",
                ".KBHHHHHHHHHHBK.",
                ".KHHHSSSSSSHHHK.",
                ".KHHSSESSESSHHK.",
                ".KHHSSESSESSHHK.",
                ".KHHSSSSSSSSHHK.",
                ".KHHHKWWWWKHHHK.",
                "..KHKWWWWWWKHK..",
                "..KKKWWWWWWKKK..",
                "...KWWBBBBWWK...",
                "..KPPPPPPPPPPK..",
                ".KPPPPPPPPPPPK..",
                "..KKKKKKKKKKK...",
                "...KSSK..KSSK...",
                "..KWWK....KWWK..",
                "..KGGK....KWWK..",
                "..KKKK....KGGK..",
                "..........KKKK.."
            };

            string[] run2 =
            {
                ".....KKKKKK.....",
                "...KKHHHHHHKK...",
                "..KHHLLLLLLHHK..",
                ".KBHHHHHHHHHHBK.",
                ".KHHHSSSSSSHHHK.",
                ".KHHSSESSESSHHK.",
                ".KHHSSESSESSHHK.",
                ".KHHSSSSSSSSHHK.",
                ".KHHHKWWWWKHHHK.",
                "..KHKWWWWWWKHK..",
                "..KKKWWWWWWKKK..",
                "...KWWBBBBWWK...",
                "..KPPPPPPPPPPK..",
                "..KPPPPPPPPPPPK.",
                "...KKKKKKKKKKK..",
                "...KSSK..KSSK...",
                "...KWWK...KWWK..",
                "...KWWK...KGGK..",
                "...KGGK...KKKK..",
                "...KKKK........."
            };

            string[] jump =
            {
                ".....KKKKKK.....",
                "...KKHHHHHHKK...",
                "..KHHLLLLLLHHK..",
                ".KBHHHHHHHHHHBK.",
                "KHHHHSSSSSSHHHHK",
                "KHHHSSESSESSHHHK",
                "KHHHSSESSESSHHHK",
                ".KHHSSSSSSSSHHK.",
                ".KSSKWWWWWWKSSK.",
                "..KKWWWWWWWWKK..",
                "...KKWWWWWWKK...",
                "...KWWBBBBWWK...",
                ".KPPPPPPPPPPPPK.",
                ".KPPPPPPPPPPPPK.",
                "..KKKKKKKKKKKK..",
                "...KSSK..KSSK...",
                "...KWWK..KWWK...",
                "...KGGK..KGGK...",
                "...KKKK..KKKK...",
                "................"
            };

            return new[]
            {
                RenderPixelArt(idle),
                RenderPixelArt(run1),
                RenderPixelArt(run2),
                RenderPixelArt(jump)
            };
        }

        private static WriteableBitmap RenderPixelArt(string[] rows)
        {
            int h = rows.Length;
            int w = rows[0].Length;
            var bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
            byte[] pixels = new byte[w * h * 4];

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color c = rows[y][x] switch
                    {
                        'K' => Color.FromRgb(28, 20, 34),      // Чёткая чёрная обводка
                        'H' => Color.FromRgb(255, 148, 186),   // Нежно-розовые волосы
                        'L' => Color.FromRgb(255, 208, 226),   // Блик на волосах
                        'B' => Color.FromRgb(240, 82, 134),    // Ярко-розовый бантик
                        'S' => Color.FromRgb(255, 226, 210),   // Светлая кожа
                        'E' => Color.FromRgb(64, 52, 92),      // Выразительные глаза
                        'W' => Color.FromRgb(255, 255, 255),   // Белая блузка/гетры
                        'P' => Color.FromRgb(255, 118, 166),   // Розовая юбочка
                        'G' => Color.FromRgb(88, 60, 86),      // Туфельки
                        _ => Color.FromArgb(0, 0, 0, 0)
                    };

                    int idx = (y * w + x) * 4;
                    pixels[idx + 0] = c.B;
                    pixels[idx + 1] = c.G;
                    pixels[idx + 2] = c.R;
                    pixels[idx + 3] = c.A;
                }
            }

            bmp.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0);
            bmp.Freeze();
            return bmp;
        }
    }
}
