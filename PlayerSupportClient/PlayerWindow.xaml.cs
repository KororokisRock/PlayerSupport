using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PlayerSupportClient.Models;
using PlayerSupportClient.Services;

namespace PlayerSupportClient
{
    public partial class PlayerWindow : Window
    {
        private readonly UserDto _currentUser;
        private readonly ApiService _apiService = new ApiService();
        private readonly DispatcherTimer _chatTimer;

        private List<ReferenceDto> _categories = new();
        private List<ReferenceDto> _statuses = new();

        private int? _lastRenderedComplaintId;
        private int _lastRenderedCommentCount = -1;
        private int _lastRenderedLastCommentId = -1;

        public PlayerWindow(UserDto user)
        {
            InitializeComponent();
            _currentUser = user;
            this.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                    this.DragMove();
            };

            _chatTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(ConfigService.Current.ChatRefreshIntervalSeconds)
            };
            _chatTimer.Tick += ChatTimer_Tick;

            UpdateChatInputState(null);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            _chatTimer.Stop();
            WindowTransitionHelper.CloseWithFade(this, shutdownApp: true);
        }

        private void BackToLauncher_Click(object sender, RoutedEventArgs e)
        {
            _chatTimer.Stop();
            GameLauncherWindow launcher = new GameLauncherWindow(_currentUser);
            WindowTransitionHelper.SwitchWindow(this, launcher);
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadReferencesAsync();
            await LoadTicketsAsync();
        }

        private async Task SafeExecuteAsync(Func<Task> action, bool silent = false)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                if (!silent)
                {
                    ShowDialogMessage($"Ошибка связи с сервером 💔\n{ex.Message}", "Ошибка");
                }
            }
        }

        private void ShowDialogMessage(string message, string title = "Уведомление")
        {
            ErrorWindow dialog = new ErrorWindow(message, title);
            if (this.IsLoaded)
                dialog.Owner = this;
            dialog.ShowDialog();
        }

        private bool ConfirmAction(string message, string title = "Подтверждение")
        {
            ErrorWindow dialog = new ErrorWindow(message, title, isConfirmation: true);
            if (this.IsLoaded)
                dialog.Owner = this;
            dialog.ShowDialog();
            return dialog.IsConfirmed;
        }

        private async Task LoadReferencesAsync(bool silent = false)
        {
            await SafeExecuteAsync(async () =>
            {
                int? previousCategoryId = CategoryComboBox.SelectedValue as int?;

                _categories = await _apiService.GetCategoriesAsync();
                _statuses = await _apiService.GetStatusesAsync();

                CategoryComboBox.ItemsSource = null;
                CategoryComboBox.DisplayMemberPath = "Name";
                CategoryComboBox.SelectedValuePath = "Id";
                CategoryComboBox.ItemsSource = _categories;

                if (previousCategoryId.HasValue && _categories.Any(c => c.Id == previousCategoryId.Value))
                {
                    CategoryComboBox.SelectedValue = previousCategoryId.Value;
                }
                else if (_categories.Count > 0)
                {
                    CategoryComboBox.SelectedIndex = 0;
                }
            }, silent);
        }

        private async Task LoadTicketsAsync(int? preserveSelectedId = null, bool silent = false)
        {
            await SafeExecuteAsync(async () =>
            {
                int? targetId = preserveSelectedId ?? (TicketsList.SelectedItem as ComplaintDto)?.Id;

                var tickets = await _apiService.GetComplaintsAsync(authorId: _currentUser.Id);
                ApiService.EnrichComplaints(tickets, _categories, _statuses);

                TicketsList.ItemsSource = tickets;

                if (targetId.HasValue)
                {
                    var match = tickets.FirstOrDefault(t => t.Id == targetId.Value);
                    if (match != null)
                    {
                        TicketsList.SelectedItem = match;
                        UpdateChatInputState(match);
                        return;
                    }
                }

                UpdateChatInputState(null);
            }, silent);
        }

        // --- НАВИГАЦИЯ ---

        private async void NavMyTickets_Click(object sender, RoutedEventArgs e)
        {
            ViewTicketsGrid.Visibility = Visibility.Visible;
            ViewNewTicketGrid.Visibility = Visibility.Collapsed;
            WindowTransitionHelper.AnimatePanelIn(ViewTicketsGrid);

            StyleActiveButton(NavMyTickets, NavNewTicket);
            await LoadReferencesAsync();
            await LoadTicketsAsync();

            if (TicketsList.SelectedItem is ComplaintDto selectedTicket)
            {
                await LoadChatAsync(selectedTicket.Id, forceRender: true);
                _chatTimer.Start();
            }
        }

        private async void NavNewTicket_Click(object sender, RoutedEventArgs e)
        {
            _chatTimer.Stop();

            ViewTicketsGrid.Visibility = Visibility.Collapsed;
            ViewNewTicketGrid.Visibility = Visibility.Visible;
            WindowTransitionHelper.AnimatePanelIn(ViewNewTicketGrid);

            StyleActiveButton(NavNewTicket, NavMyTickets);
            await LoadReferencesAsync();
        }

        private void StyleActiveButton(Button active, Button inactive)
        {
            active.Background = (SolidColorBrush)new BrushConverter().ConvertFrom("#FF93A8")!;
            active.Foreground = Brushes.White;
            inactive.Background = (SolidColorBrush)new BrushConverter().ConvertFrom("#FFD1DC")!;
            inactive.Foreground = (SolidColorBrush)new BrushConverter().ConvertFrom("#555")!;
        }

        // --- ЧАТ, СТАТУС И УДАЛЕНИЕ ---

        private void UpdateChatInputState(ComplaintDto? ticket)
        {
            if (ticket == null)
            {
                SelectedTicketHeaderText.Text = "Чат с поддержкой 💬";
                SelectedTicketStatusBadge.Visibility = Visibility.Collapsed;
                DeletePlayerTicketButton.Visibility = Visibility.Collapsed;
                ClosedTicketBanner.Visibility = Visibility.Collapsed;
                MessageInput.IsEnabled = false;
                SendCommentButton.IsEnabled = false;
                return;
            }

            SelectedTicketHeaderText.Text = $"Тикет #{ticket.Id} · {ticket.CategoryName}";
            SelectedTicketStatusBadge.Visibility = Visibility.Visible;
            SelectedTicketStatusBadge.Background = (SolidColorBrush)new BrushConverter().ConvertFrom(ticket.StatusBadgeBackground)!;
            SelectedTicketStatusText.Text = ticket.StatusName;
            SelectedTicketStatusText.Foreground = (SolidColorBrush)new BrushConverter().ConvertFrom(ticket.StatusBadgeForeground)!;
            DeletePlayerTicketButton.Visibility = Visibility.Visible;

            if (ticket.IsClosed)
            {
                ClosedTicketBanner.Visibility = Visibility.Visible;
                MessageInput.IsEnabled = false;
                SendCommentButton.IsEnabled = false;
            }
            else
            {
                ClosedTicketBanner.Visibility = Visibility.Collapsed;
                MessageInput.IsEnabled = true;
                SendCommentButton.IsEnabled = true;
            }
        }

        private async void TicketsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TicketsList.SelectedItem is ComplaintDto selectedTicket)
            {
                UpdateChatInputState(selectedTicket);
                ResetChatRenderCache();
                await LoadChatAsync(selectedTicket.Id, forceRender: true);
                _chatTimer.Start();
            }
            else
            {
                _chatTimer.Stop();
                UpdateChatInputState(null);
                ResetChatRenderCache();
                ChatPanel.Children.Clear();
                ChatPanel.Children.Add(new TextBlock
                {
                    Text = "Выберите жалобу слева, чтобы открыть чат...",
                    Foreground = Brushes.Gray,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 20, 0, 0)
                });
            }
        }

        private async void ChatTimer_Tick(object sender, EventArgs e)
        {
            if (TicketsList.SelectedItem is ComplaintDto selectedTicket)
            {
                await LoadChatAsync(selectedTicket.Id, silent: true);
            }
        }

        private void ResetChatRenderCache()
        {
            _lastRenderedComplaintId = null;
            _lastRenderedCommentCount = -1;
            _lastRenderedLastCommentId = -1;
        }

        private async Task LoadChatAsync(int complaintId, bool silent = false, bool forceRender = false)
        {
            await SafeExecuteAsync(async () =>
            {
                var comments = await _apiService.GetCommentsAsync(complaintId);
                int lastId = comments.Count > 0 ? comments[^1].Id : 0;

                if (!forceRender &&
                    _lastRenderedComplaintId == complaintId &&
                    _lastRenderedCommentCount == comments.Count &&
                    _lastRenderedLastCommentId == lastId)
                {
                    return;
                }

                _lastRenderedComplaintId = complaintId;
                _lastRenderedCommentCount = comments.Count;
                _lastRenderedLastCommentId = lastId;

                ChatPanel.Children.Clear();

                if (comments.Count == 0)
                {
                    ChatPanel.Children.Add(new TextBlock
                    {
                        Text = "Сообщений пока нет...",
                        Foreground = Brushes.Gray,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 20, 0, 0)
                    });
                    return;
                }

                var brushConverter = new BrushConverter();
                foreach (var comment in comments)
                {
                    bool isMine = comment.AuthorId == _currentUser.Id;

                    Border bubble = new Border
                    {
                        Background = isMine ? Brushes.White : (SolidColorBrush)brushConverter.ConvertFrom("#FFF0F5")!,
                        BorderBrush = (SolidColorBrush)brushConverter.ConvertFrom("#FFD1DC")!,
                        BorderThickness = new Thickness(2),
                        CornerRadius = new CornerRadius(15),
                        Padding = new Thickness(12, 8, 12, 8),
                        Margin = new Thickness(0, 0, 0, 10),
                        MaxWidth = 420,
                        HorizontalAlignment = isMine ? HorizontalAlignment.Right : HorizontalAlignment.Left
                    };

                    StackPanel sp = new StackPanel();

                    Grid header = new Grid();
                    header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    var authorBlock = new TextBlock
                    {
                        Text = isMine ? "Вы" : "Поддержка",
                        FontWeight = FontWeights.Bold,
                        Foreground = (SolidColorBrush)brushConverter.ConvertFrom("#FF93A8")!,
                        FontSize = 11
                    };
                    Grid.SetColumn(authorBlock, 0);

                    var timeBlock = new TextBlock
                    {
                        Text = comment.CreatedAt.ToString("dd.MM.yy HH:mm"),
                        Foreground = (SolidColorBrush)brushConverter.ConvertFrom("#999")!,
                        FontSize = 10,
                        Margin = new Thickness(12, 1, 0, 0),
                        HorizontalAlignment = HorizontalAlignment.Right
                    };
                    Grid.SetColumn(timeBlock, 1);

                    header.Children.Add(authorBlock);
                    header.Children.Add(timeBlock);

                    sp.Children.Add(header);
                    sp.Children.Add(new TextBlock
                    {
                        Text = comment.Content,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = (SolidColorBrush)brushConverter.ConvertFrom("#555")!,
                        Margin = new Thickness(0, 5, 0, 0)
                    });

                    bubble.Child = sp;
                    ChatPanel.Children.Add(bubble);
                }

                ChatScrollViewer.ScrollToEnd();
            }, silent);
        }

        private void MessageInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && SendCommentButton.IsEnabled)
            {
                SendComment_Click(sender, e);
            }
        }

        private async void SendComment_Click(object sender, RoutedEventArgs e)
        {
            if (TicketsList.SelectedItem is not ComplaintDto selectedTicket)
                return;

            if (selectedTicket.IsClosed)
            {
                ShowDialogMessage("Тикет закрыт 🔒 — отправка сообщений недоступна.", "Тикет закрыт");
                UpdateChatInputState(selectedTicket);
                return;
            }

            string text = MessageInput.Text;
            if (string.IsNullOrWhiteSpace(text))
                return;

            SendCommentButton.IsEnabled = false;
            MessageInput.IsEnabled = false;

            try
            {
                await SafeExecuteAsync(async () =>
                {
                    var newComment = new CommentDto
                    {
                        ComplaintId = selectedTicket.Id,
                        AuthorId = _currentUser.Id,
                        Content = text.Trim()
                    };

                    var result = await _apiService.SendCommentAsync(newComment);
                    if (result.Success)
                    {
                        MessageInput.Text = string.Empty;
                        await LoadTicketsAsync(selectedTicket.Id);
                        await LoadChatAsync(selectedTicket.Id, forceRender: true);
                    }
                    else
                    {
                        ShowDialogMessage(result.ErrorMessage ?? "Не удалось отправить сообщение.", "Ошибка отправки 💔");
                    }
                });
            }
            finally
            {
                UpdateChatInputState(TicketsList.SelectedItem as ComplaintDto);
            }
        }

        private async void DeletePlayerTicket_Click(object sender, RoutedEventArgs e)
        {
            if (TicketsList.SelectedItem is not ComplaintDto selectedTicket)
                return;

            if (!ConfirmAction($"Удалить тикет #{selectedTicket.Id}? Это действие нельзя отменить.", "Удаление тикета"))
                return;

            DeletePlayerTicketButton.IsEnabled = false;

            try
            {
                await SafeExecuteAsync(async () =>
                {
                    var result = await _apiService.DeleteComplaintAsync(selectedTicket.Id);
                    if (result.Success)
                    {
                        _chatTimer.Stop();
                        ResetChatRenderCache();
                        ShowDialogMessage($"Тикет #{selectedTicket.Id} успешно удалён 🗑️", "Готово");
                        await LoadTicketsAsync();
                    }
                    else
                    {
                        ShowDialogMessage(result.ErrorMessage ?? "Не удалось удалить тикет.", "Ошибка удаления 💔");
                    }
                });
            }
            finally
            {
                DeletePlayerTicketButton.IsEnabled = true;
            }
        }

        // --- СОЗДАНИЕ НОВОЙ ЖАЛОБЫ ---

        private async void SubmitNewTicket_Click(object sender, RoutedEventArgs e)
        {
            string description = DescriptionBox.Text;

            if (string.IsNullOrWhiteSpace(description) || CategoryComboBox.SelectedValue == null)
            {
                ShowDialogMessage("Заполни все поля, бака! 💢", "Проверьте форму");
                return;
            }

            SubmitTicketButton.IsEnabled = false;
            CategoryComboBox.IsEnabled = false;
            DescriptionBox.IsEnabled = false;

            try
            {
                await SafeExecuteAsync(async () =>
                {
                    var newComplaint = new ComplaintDto
                    {
                        AuthorId = _currentUser.Id,
                        CategoryId = (int)CategoryComboBox.SelectedValue,
                        StatusId = ApiService.GetOpenStatusId(_statuses),
                        Description = description.Trim()
                    };

                    var result = await _apiService.CreateComplaintAsync(newComplaint);
                    if (result.Success)
                    {
                        ShowDialogMessage("Жалоба успешно отправлена! ✨", "Готово");
                        DescriptionBox.Text = string.Empty;
                        NavMyTickets_Click(this, new RoutedEventArgs());
                    }
                    else
                    {
                        ShowDialogMessage(result.ErrorMessage ?? "Не удалось создать жалобу.", "Ошибка создания 💔");
                    }
                });
            }
            finally
            {
                SubmitTicketButton.IsEnabled = true;
                CategoryComboBox.IsEnabled = true;
                DescriptionBox.IsEnabled = true;
            }
        }
    }
}
