using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PlayerSupportClient.Models;
using PlayerSupportClient.Services;

namespace PlayerSupportClient
{
    public partial class AdminWindow : Window
    {
        private readonly UserDto _currentUser;
        private readonly ApiService _apiService = new ApiService();
        private readonly DispatcherTimer _chatTimer;

        private ComplaintDto? _selectedTicketForDetail;
        private List<ReferenceDto> _categories = new();
        private List<ReferenceDto> _statuses = new();
        private bool _isInitializingFilters;
        private string _sortProperty = "CreatedAt";
        private ListSortDirection _sortDirection = ListSortDirection.Descending;
        private GridViewColumnHeader? _lastSortedHeader;

        private int? _lastRenderedComplaintId;
        private int _lastRenderedCommentCount = -1;
        private int _lastRenderedLastCommentId = -1;

        public AdminWindow(UserDto user)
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

            UpdateSelectedAdminTicketControls(null);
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
            await LoadAllTicketsAsync();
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

        private async Task LoadReferencesAsync(bool preserveFilterSelection = false)
        {
            await SafeExecuteAsync(async () =>
            {
                int? prevCategory = preserveFilterSelection ? FilterCategoryComboBox.SelectedValue as int? : null;
                int? prevStatus = preserveFilterSelection ? FilterStatusComboBox.SelectedValue as int? : null;
                int? prevAdminStatus = preserveFilterSelection ? AdminStatusComboBox.SelectedValue as int? : null;

                _categories = await _apiService.GetCategoriesAsync();
                _statuses = await _apiService.GetStatusesAsync();

                _isInitializingFilters = true;
                try
                {
                    var categoryFilters = new List<ReferenceDto> { new ReferenceDto { Id = 0, Name = "Все категории" } };
                    categoryFilters.AddRange(_categories);
                    FilterCategoryComboBox.DisplayMemberPath = "Name";
                    FilterCategoryComboBox.SelectedValuePath = "Id";
                    FilterCategoryComboBox.ItemsSource = categoryFilters;
                    FilterCategoryComboBox.SelectedValue =
                        prevCategory.HasValue && categoryFilters.Any(c => c.Id == prevCategory.Value)
                            ? prevCategory.Value
                            : 0;

                    var statusFilters = new List<ReferenceDto> { new ReferenceDto { Id = 0, Name = "Все статусы" } };
                    statusFilters.AddRange(_statuses);
                    FilterStatusComboBox.DisplayMemberPath = "Name";
                    FilterStatusComboBox.SelectedValuePath = "Id";
                    FilterStatusComboBox.ItemsSource = statusFilters;
                    FilterStatusComboBox.SelectedValue =
                        prevStatus.HasValue && statusFilters.Any(s => s.Id == prevStatus.Value)
                            ? prevStatus.Value
                            : 0;

                    AdminStatusComboBox.DisplayMemberPath = "Name";
                    AdminStatusComboBox.SelectedValuePath = "Id";
                    AdminStatusComboBox.ItemsSource = _statuses;
                    if (prevAdminStatus.HasValue && _statuses.Any(s => s.Id == prevAdminStatus.Value))
                    {
                        AdminStatusComboBox.SelectedValue = prevAdminStatus.Value;
                    }
                }
                finally
                {
                    _isInitializingFilters = false;
                }
            });
        }

        // --- 1. ОБЩАЯ БАЗА И ДЕТАЛИ ---

        private async Task LoadAllTicketsAsync()
        {
            await SafeExecuteAsync(async () =>
            {
                int? categoryFilter = FilterCategoryComboBox.SelectedValue is int catId && catId > 0 ? catId : null;
                int? statusFilter = FilterStatusComboBox.SelectedValue is int stId && stId > 0 ? stId : null;

                var tickets = await _apiService.GetComplaintsAsync(categoryId: categoryFilter, statusId: statusFilter);
                ApiService.EnrichComplaints(tickets, _categories, _statuses);

                AllTicketsTable.ItemsSource = tickets;
                ApplyTableSort();
            });
        }

        private async void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingFilters || !this.IsLoaded) return;
            await LoadAllTicketsAsync();
        }

        private void AllTicketsTable_HeaderClick(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is not GridViewColumnHeader header || header.Role == GridViewColumnHeaderRole.Padding)
                return;

            string? propertyName = header.Tag as string;
            if (string.IsNullOrWhiteSpace(propertyName))
                return;

            if (_sortProperty == propertyName)
            {
                _sortDirection = _sortDirection == ListSortDirection.Ascending
                    ? ListSortDirection.Descending
                    : ListSortDirection.Ascending;
            }
            else
            {
                _sortProperty = propertyName;
                _sortDirection = propertyName == "CreatedAt" || propertyName == "Id"
                    ? ListSortDirection.Descending
                    : ListSortDirection.Ascending;
            }

            UpdateSortHeaderIndicators(header);
            ApplyTableSort();
        }

        private void UpdateSortHeaderIndicators(GridViewColumnHeader activeHeader)
        {
            if (AllTicketsTable.View is GridView gridView)
            {
                foreach (var col in gridView.Columns)
                {
                    if (col.Header is GridViewColumnHeader h && h.Content is string text)
                    {
                        h.Content = text.Replace(" ▲", string.Empty).Replace(" ▼", string.Empty);
                    }
                }
            }

            if (activeHeader.Content is string activeText)
            {
                string arrow = _sortDirection == ListSortDirection.Ascending ? " ▲" : " ▼";
                activeHeader.Content = activeText.Replace(" ▲", string.Empty).Replace(" ▼", string.Empty) + arrow;
            }

            _lastSortedHeader = activeHeader;
        }

        private void ApplyTableSort()
        {
            var view = CollectionViewSource.GetDefaultView(AllTicketsTable.ItemsSource);
            if (view == null) return;

            view.SortDescriptions.Clear();
            view.SortDescriptions.Add(new SortDescription(_sortProperty, _sortDirection));
            view.Refresh();
        }

        private async void RefreshAllTickets_Click(object sender, RoutedEventArgs e)
        {
            RefreshAllTicketsButton.IsEnabled = false;
            try
            {
                await LoadReferencesAsync(preserveFilterSelection: true);
                await LoadAllTicketsAsync();
            }
            finally
            {
                RefreshAllTicketsButton.IsEnabled = true;
            }
        }

        private void AllTicketsTable_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (AllTicketsTable.SelectedItem is ComplaintDto ticket)
            {
                _selectedTicketForDetail = ticket;

                DetailIdText.Text = $"Тикет #{ticket.Id} · {ticket.CategoryName}";
                DetailStatusBadge.Background = (SolidColorBrush)new BrushConverter().ConvertFrom(ticket.StatusBadgeBackground)!;
                DetailStatusText.Text = ticket.StatusName;
                DetailStatusText.Foreground = (SolidColorBrush)new BrushConverter().ConvertFrom(ticket.StatusBadgeForeground)!;
                string assigneeInfo = ticket.AssigneeId.HasValue
                    ? (ticket.AssigneeId == _currentUser.Id ? "Вы" : $"Специалист #{ticket.AssigneeId}")
                    : "Не назначен";
                DetailDateText.Text = $"Создан: {ticket.CreatedAt:dd.MM.yyyy HH:mm} | Автор: {ticket.AuthorDisplay} | Исполнитель: {assigneeInfo}";
                DetailDescriptionText.Text = ticket.Description;

                if (ticket.IsClosed)
                {
                    TakeTicketButton.IsEnabled = false;
                    TakeTicketButton.Content = "Тикет закрыт 🔒";
                }
                else if (ticket.AssigneeId == _currentUser.Id)
                {
                    TakeTicketButton.IsEnabled = true;
                    TakeTicketButton.Content = "Открыть в «Моих тикетах» 💬";
                }
                else
                {
                    TakeTicketButton.IsEnabled = true;
                    TakeTicketButton.Content = "Взять в работу ✨";
                }

                ViewAllTicketsGrid.Visibility = Visibility.Collapsed;
                ViewMyTicketsGrid.Visibility = Visibility.Collapsed;
                ViewTicketDetailGrid.Visibility = Visibility.Visible;
                WindowTransitionHelper.AnimatePanelIn(ViewTicketDetailGrid);
            }
        }

        private async void TakeTicket_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedTicketForDetail == null) return;

            if (_selectedTicketForDetail.AssigneeId == _currentUser.Id && !_selectedTicketForDetail.IsClosed)
            {
                await OpenMyTicketsAsync(_selectedTicketForDetail.Id);
                return;
            }

            TakeTicketButton.IsEnabled = false;
            DeleteDetailTicketButton.IsEnabled = false;

            try
            {
                await SafeExecuteAsync(async () =>
                {
                    int inProgressId = ApiService.GetInProgressStatusId(_statuses);
                    var result = await _apiService.AssignComplaintAsync(_selectedTicketForDetail.Id, _currentUser.Id, inProgressId);

                    if (result.Success)
                    {
                        int takenId = _selectedTicketForDetail.Id;
                        ShowDialogMessage("Тикет взят в работу и переведён в статус «В работе»! ✨", "Готово");
                        await OpenMyTicketsAsync(takenId);
                    }
                    else
                    {
                        ShowDialogMessage(result.ErrorMessage ?? "Не удалось взять тикет в работу.", "Ошибка назначения 💔");
                    }
                });
            }
            finally
            {
                TakeTicketButton.IsEnabled = true;
                DeleteDetailTicketButton.IsEnabled = true;
            }
        }

        private async void DeleteDetailTicket_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedTicketForDetail == null) return;

            if (!ConfirmAction($"Удалить тикет #{_selectedTicketForDetail.Id}? Это действие нельзя отменить.", "Удаление тикета"))
                return;

            TakeTicketButton.IsEnabled = false;
            DeleteDetailTicketButton.IsEnabled = false;

            try
            {
                await SafeExecuteAsync(async () =>
                {
                    var result = await _apiService.DeleteComplaintAsync(_selectedTicketForDetail.Id);
                    if (result.Success)
                    {
                        ShowDialogMessage($"Тикет #{_selectedTicketForDetail.Id} удалён 🗑️", "Готово");
                        _selectedTicketForDetail = null;
                        NavAllTickets_Click(this, new RoutedEventArgs());
                    }
                    else
                    {
                        ShowDialogMessage(result.ErrorMessage ?? "Не удалось удалить тикет.", "Ошибка удаления 💔");
                    }
                });
            }
            finally
            {
                TakeTicketButton.IsEnabled = true;
                DeleteDetailTicketButton.IsEnabled = true;
            }
        }

        // --- 2. НАВИГАЦИЯ ---

        private async void NavAllTickets_Click(object sender, RoutedEventArgs e)
        {
            _chatTimer.Stop();

            ViewAllTicketsGrid.Visibility = Visibility.Visible;
            ViewTicketDetailGrid.Visibility = Visibility.Collapsed;
            ViewMyTicketsGrid.Visibility = Visibility.Collapsed;
            WindowTransitionHelper.AnimatePanelIn(ViewAllTicketsGrid);

            StyleActiveButton(NavAllTickets, NavMyTickets);
            await LoadReferencesAsync(preserveFilterSelection: true);
            await LoadAllTicketsAsync();
        }

        private async void NavMyTickets_Click(object sender, RoutedEventArgs e)
        {
            await OpenMyTicketsAsync();
        }

        private async Task OpenMyTicketsAsync(int? selectTicketId = null)
        {
            ViewAllTicketsGrid.Visibility = Visibility.Collapsed;
            ViewTicketDetailGrid.Visibility = Visibility.Collapsed;
            ViewMyTicketsGrid.Visibility = Visibility.Visible;
            WindowTransitionHelper.AnimatePanelIn(ViewMyTicketsGrid);

            StyleActiveButton(NavMyTickets, NavAllTickets);
            await LoadReferencesAsync(preserveFilterSelection: true);
            await LoadMyTicketsAsync(selectTicketId);
        }

        private void StyleActiveButton(Button active, Button inactive)
        {
            active.Background = (SolidColorBrush)new BrushConverter().ConvertFrom("#FF93A8")!;
            active.Foreground = Brushes.White;
            inactive.Background = (SolidColorBrush)new BrushConverter().ConvertFrom("#FFD1DC")!;
            inactive.Foreground = (SolidColorBrush)new BrushConverter().ConvertFrom("#555")!;
        }

        // --- 3. МОИ ТИКЕТЫ, СТАТУСЫ, УДАЛЕНИЕ И ЧАТ ---

        private async void ShowClosedCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (!this.IsLoaded) return;
            await LoadMyTicketsAsync();
        }

        private async Task LoadMyTicketsAsync(int? preserveSelectedId = null)
        {
            await SafeExecuteAsync(async () =>
            {
                int? targetId = preserveSelectedId ?? (MyTicketsList.SelectedItem as ComplaintDto)?.Id;
                bool showClosed = ShowClosedCheckBox.IsChecked == true;

                var allTickets = await _apiService.GetComplaintsAsync();
                ApiService.EnrichComplaints(allTickets, _categories, _statuses);

                var myTickets = allTickets
                    .Where(t => t.AssigneeId == _currentUser.Id && (showClosed || !t.IsClosed))
                    .ToList();

                MyTicketsList.ItemsSource = myTickets;

                if (targetId.HasValue)
                {
                    var match = myTickets.FirstOrDefault(t => t.Id == targetId.Value);
                    if (match != null)
                    {
                        MyTicketsList.SelectedItem = match;
                        UpdateSelectedAdminTicketControls(match);
                        return;
                    }
                }

                UpdateSelectedAdminTicketControls(null);
            });
        }

        private void UpdateSelectedAdminTicketControls(ComplaintDto? ticket)
        {
            if (ticket == null)
            {
                AdminSelectedTicketTitle.Text = "Чат с игроком 💬";
                TicketActionsBar.Visibility = Visibility.Collapsed;
                AdminClosedBanner.Visibility = Visibility.Collapsed;
                AdminMessageInput.IsEnabled = false;
                SendAdminCommentButton.IsEnabled = false;
                return;
            }

            AdminSelectedTicketTitle.Text = $"Тикет #{ticket.Id} · {ticket.CategoryName} ({ticket.AuthorDisplay})";
            TicketActionsBar.Visibility = Visibility.Visible;
            AdminStatusComboBox.SelectedValue = ticket.StatusId;
            CloseTicketButton.IsEnabled = !ticket.IsClosed;

            if (ticket.IsClosed)
            {
                AdminClosedBanner.Visibility = Visibility.Visible;
                AdminMessageInput.IsEnabled = false;
                SendAdminCommentButton.IsEnabled = false;
            }
            else
            {
                AdminClosedBanner.Visibility = Visibility.Collapsed;
                AdminMessageInput.IsEnabled = true;
                SendAdminCommentButton.IsEnabled = true;
            }
        }

        private async void MyTicketsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (MyTicketsList.SelectedItem is ComplaintDto selectedTicket)
            {
                UpdateSelectedAdminTicketControls(selectedTicket);
                ResetChatRenderCache();
                await LoadAdminChatAsync(selectedTicket, forceRender: true);
                _chatTimer.Start();
            }
            else
            {
                _chatTimer.Stop();
                UpdateSelectedAdminTicketControls(null);
                ResetChatRenderCache();
                AdminChatPanel.Children.Clear();
                AdminChatPanel.Children.Add(new TextBlock
                {
                    Text = "Выберите тикет слева...",
                    Foreground = Brushes.Gray,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 20, 0, 0)
                });
            }
        }

        private async void ChatTimer_Tick(object sender, EventArgs e)
        {
            if (MyTicketsList.SelectedItem is ComplaintDto selectedTicket)
            {
                await LoadAdminChatAsync(selectedTicket, silent: true);
            }
        }

        private void ResetChatRenderCache()
        {
            _lastRenderedComplaintId = null;
            _lastRenderedCommentCount = -1;
            _lastRenderedLastCommentId = -1;
        }

        private async Task LoadAdminChatAsync(ComplaintDto ticket, bool silent = false, bool forceRender = false)
        {
            await SafeExecuteAsync(async () =>
            {
                var comments = await _apiService.GetCommentsAsync(ticket.Id);
                int lastId = comments.Count > 0 ? comments[^1].Id : 0;

                if (!forceRender &&
                    _lastRenderedComplaintId == ticket.Id &&
                    _lastRenderedCommentCount == comments.Count &&
                    _lastRenderedLastCommentId == lastId)
                {
                    return;
                }

                _lastRenderedComplaintId = ticket.Id;
                _lastRenderedCommentCount = comments.Count;
                _lastRenderedLastCommentId = lastId;

                AdminChatPanel.Children.Clear();

                if (comments.Count == 0)
                {
                    AdminChatPanel.Children.Add(new TextBlock
                    {
                        Text = "Напишите первое сообщение...",
                        Foreground = Brushes.Gray,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 20, 0, 0)
                    });
                    return;
                }

                var brushConverter = new BrushConverter();
                foreach (var comment in comments)
                {
                    // Сообщение автора тикета — всегда «Игрок» (слева); остальные — поддержка (справа)
                    bool isPlayerMessage = comment.AuthorId == ticket.AuthorId && comment.AuthorId != _currentUser.Id
                        || (comment.AuthorId == ticket.AuthorId && ticket.AuthorId != ticket.AssigneeId);
                    bool isSupportSide = !isPlayerMessage;

                    string authorLabel = isPlayerMessage
                        ? "Игрок"
                        : (comment.AuthorId == _currentUser.Id ? "Вы (Поддержка)" : "Поддержка");

                    Border bubble = new Border
                    {
                        Background = isSupportSide ? Brushes.White : (SolidColorBrush)brushConverter.ConvertFrom("#FFF0F5")!,
                        BorderBrush = (SolidColorBrush)brushConverter.ConvertFrom("#FFD1DC")!,
                        BorderThickness = new Thickness(2),
                        CornerRadius = new CornerRadius(15),
                        Padding = new Thickness(12, 8, 12, 8),
                        Margin = new Thickness(0, 0, 0, 10),
                        MaxWidth = 420,
                        HorizontalAlignment = isSupportSide ? HorizontalAlignment.Right : HorizontalAlignment.Left
                    };

                    StackPanel sp = new StackPanel();

                    Grid header = new Grid();
                    header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    var authorBlock = new TextBlock
                    {
                        Text = authorLabel,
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
                    AdminChatPanel.Children.Add(bubble);
                }

                AdminChatScrollViewer.ScrollToEnd();
            }, silent);
        }

        private void AdminMessageInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && SendAdminCommentButton.IsEnabled)
            {
                SendAdminComment_Click(sender, e);
            }
        }

        private async void SendAdminComment_Click(object sender, RoutedEventArgs e)
        {
            if (MyTicketsList.SelectedItem is not ComplaintDto selectedTicket)
                return;

            if (selectedTicket.IsClosed)
            {
                ShowDialogMessage("Тикет закрыт 🔒 — смените статус, чтобы отправить сообщение.", "Тикет закрыт");
                return;
            }

            string text = AdminMessageInput.Text;
            if (string.IsNullOrWhiteSpace(text))
                return;

            SendAdminCommentButton.IsEnabled = false;
            AdminMessageInput.IsEnabled = false;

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
                        AdminMessageInput.Text = string.Empty;
                        await LoadAdminChatAsync(selectedTicket, forceRender: true);
                    }
                    else
                    {
                        ShowDialogMessage(result.ErrorMessage ?? "Не удалось отправить сообщение.", "Ошибка отправки 💔");
                    }
                });
            }
            finally
            {
                UpdateSelectedAdminTicketControls(MyTicketsList.SelectedItem as ComplaintDto);
            }
        }

        private async void SaveStatus_Click(object sender, RoutedEventArgs e)
        {
            if (MyTicketsList.SelectedItem is not ComplaintDto selectedTicket)
                return;

            if (AdminStatusComboBox.SelectedValue is not int newStatusId)
                return;

            if (newStatusId == selectedTicket.StatusId)
                return;

            bool isReopeningToOpen = newStatusId == ApiService.GetOpenStatusId(_statuses);
            SetTicketActionButtonsEnabled(false);

            try
            {
                await SafeExecuteAsync(async () =>
                {
                    var result = await _apiService.UpdateComplaintStatusAsync(
                        selectedTicket.Id,
                        newStatusId,
                        unassignIfOpen: isReopeningToOpen);

                    if (result.Success)
                    {
                        string newStatusName = _statuses.FirstOrDefault(s => s.Id == newStatusId)?.Name ?? $"#{newStatusId}";
                        if (isReopeningToOpen)
                        {
                            _chatTimer.Stop();
                            ResetChatRenderCache();
                            ShowDialogMessage(
                                $"Тикет #{selectedTicket.Id} переведён в статус «{newStatusName}» и возвращён в общую базу ✨",
                                "Готово");
                            await LoadMyTicketsAsync();
                        }
                        else
                        {
                            ShowDialogMessage($"Статус тикета #{selectedTicket.Id} изменён на «{newStatusName}» ✨", "Готово");
                            await LoadMyTicketsAsync(selectedTicket.Id);
                        }
                    }
                    else
                    {
                        ShowDialogMessage(result.ErrorMessage ?? "Не удалось изменить статус тикета.", "Ошибка обновления 💔");
                    }
                });
            }
            finally
            {
                SetTicketActionButtonsEnabled(true);
                UpdateSelectedAdminTicketControls(MyTicketsList.SelectedItem as ComplaintDto);
            }
        }

        private async void CloseTicket_Click(object sender, RoutedEventArgs e)
        {
            if (MyTicketsList.SelectedItem is not ComplaintDto selectedTicket)
                return;

            int closedStatusId = ApiService.GetClosedStatusId(_statuses);
            SetTicketActionButtonsEnabled(false);

            try
            {
                await SafeExecuteAsync(async () =>
                {
                    var result = await _apiService.UpdateComplaintStatusAsync(selectedTicket.Id, closedStatusId);
                    if (result.Success)
                    {
                        ShowDialogMessage("Тикет успешно закрыт! 🔒", "Готово");
                        await LoadMyTicketsAsync(selectedTicket.Id);
                    }
                    else
                    {
                        ShowDialogMessage(result.ErrorMessage ?? "Не удалось закрыть тикет.", "Ошибка закрытия 💔");
                    }
                });
            }
            finally
            {
                SetTicketActionButtonsEnabled(true);
                UpdateSelectedAdminTicketControls(MyTicketsList.SelectedItem as ComplaintDto);
            }
        }

        private async void DeleteAdminTicket_Click(object sender, RoutedEventArgs e)
        {
            if (MyTicketsList.SelectedItem is not ComplaintDto selectedTicket)
                return;

            if (!ConfirmAction($"Удалить тикет #{selectedTicket.Id}? Это действие нельзя отменить.", "Удаление тикета"))
                return;

            SetTicketActionButtonsEnabled(false);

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
                        await LoadMyTicketsAsync();
                    }
                    else
                    {
                        ShowDialogMessage(result.ErrorMessage ?? "Не удалось удалить тикет.", "Ошибка удаления 💔");
                    }
                });
            }
            finally
            {
                SetTicketActionButtonsEnabled(true);
                UpdateSelectedAdminTicketControls(MyTicketsList.SelectedItem as ComplaintDto);
            }
        }

        private void SetTicketActionButtonsEnabled(bool isEnabled)
        {
            AdminStatusComboBox.IsEnabled = isEnabled;
            SaveStatusButton.IsEnabled = isEnabled;
            CloseTicketButton.IsEnabled = isEnabled;
            DeleteAdminTicketButton.IsEnabled = isEnabled;
        }
    }
}
