using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using PlayerSupportClient.Models;

namespace PlayerSupportClient.Services
{
    public class ApiService
    {
        // Флаг берётся из appsettings.json рядом с exe.
        // true  -> локальная заглушка для тестирования UI
        // false -> реальные HTTP-запросы к серверу из appsettings.json
        public static bool UseMockData => ConfigService.Current.UseMockData;

        private static readonly HttpClient _httpClient;
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static string? _refreshToken;
        private static string? _accessToken;

        // --- Локальное хранилище (работает ТОЛЬКО при UseMockData == true) ---
        private static readonly object _mockLock = new();
        private static int _nextComplaintId = 106;
        private static int _nextCommentId = 206;

        private static readonly List<ReferenceDto> _mockCategories = new()
        {
            new ReferenceDto { Id = 1, Name = "Чит-репорт" },
            new ReferenceDto { Id = 2, Name = "Токсичность" },
            new ReferenceDto { Id = 3, Name = "Проблемы с оплатой" },
            new ReferenceDto { Id = 4, Name = "Баги и ошибки" }
        };

        private static readonly List<ReferenceDto> _mockStatuses = new()
        {
            new ReferenceDto { Id = 1, Name = "Открыт" },
            new ReferenceDto { Id = 2, Name = "В работе" },
            new ReferenceDto { Id = 3, Name = "Закрыт" }
        };

        private static readonly Dictionary<int, string> _mockUsers = new()
        {
            { 1, "Lulu" },
            { 2, "SakuraChan" },
            { 3, "KaitoGG" },
            { 99, "SupportBot" }
        };

        private static readonly List<ComplaintDto> _mockComplaints = new()
        {
            new ComplaintDto
            {
                Id = 101,
                AuthorId = 2,
                AssigneeId = null,
                CategoryId = 1,
                StatusId = 1,
                Description = "Игрок под ником ShadowFox стреляет сквозь стены на рейтинговой арене.",
                CreatedAt = DateTime.Now.AddHours(-3)
            },
            new ComplaintDto
            {
                Id = 102,
                AuthorId = 3,
                AssigneeId = null,
                CategoryId = 3,
                StatusId = 1,
                Description = "Оплатил боевой пропуск, деньги списались, но награды не пришли на аккаунт.",
                CreatedAt = DateTime.Now.AddHours(-1).AddMinutes(-20)
            },
            // Тикет в работе у Lulu (#1), автор — игрок SakuraChan (#2)
            new ComplaintDto
            {
                Id = 103,
                AuthorId = 2,
                AssigneeId = 1,
                CategoryId = 2,
                StatusId = 2,
                Description = "Оскорбления в командном чате во время матча #4821.",
                CreatedAt = DateTime.Now.AddHours(-5)
            },
            // Закрытый тикет, который вела Lulu (#1), автор — KaitoGG (#3)
            new ComplaintDto
            {
                Id = 104,
                AuthorId = 3,
                AssigneeId = 1,
                CategoryId = 4,
                StatusId = 3,
                Description = "Зависание экрана загрузки после обновления 1.4.2.",
                CreatedAt = DateTime.Now.AddDays(-1)
            },
            // Собственный тикет Lulu (#1) для проверки окна «Техподдержка» от лица игрока
            new ComplaintDto
            {
                Id = 105,
                AuthorId = 1,
                AssigneeId = 99,
                CategoryId = 3,
                StatusId = 2,
                Description = "Не отображается купленный скин после перезахода в игру.",
                CreatedAt = DateTime.Now.AddHours(-2)
            }
        };

        private static readonly List<CommentDto> _mockComments = new()
        {
            // Чат тикета #103: игрок (#2) -> поддержка Lulu (#1)
            new CommentDto
            {
                Id = 201,
                ComplaintId = 103,
                AuthorId = 2,
                Content = "Прикладываю время инцидента: 14:32 по серверу.",
                CreatedAt = DateTime.Now.AddHours(-4).AddMinutes(-45)
            },
            new CommentDto
            {
                Id = 202,
                ComplaintId = 103,
                AuthorId = 1,
                Content = "Приняли в работу, проверяем логи чата!",
                CreatedAt = DateTime.Now.AddHours(-4).AddMinutes(-10)
            },
            // Чат тикета #104: игрок (#3) -> поддержка Lulu (#1)
            new CommentDto
            {
                Id = 203,
                ComplaintId = 104,
                AuthorId = 1,
                Content = "Исправлено в хотфиксе 1.4.3. Тикет закрыт.",
                CreatedAt = DateTime.Now.AddHours(-20)
            },
            // Чат тикета #105: Lulu как игрок (#1) -> поддержка (#99)
            new CommentDto
            {
                Id = 204,
                ComplaintId = 105,
                AuthorId = 1,
                Content = "Покупала набор сегодня утром, чек могу приложить.",
                CreatedAt = DateTime.Now.AddHours(-1).AddMinutes(-40)
            },
            new CommentDto
            {
                Id = 205,
                ComplaintId = 105,
                AuthorId = 99,
                Content = "Проверяем транзакцию на сервере, скоро вернёмся с ответом!",
                CreatedAt = DateTime.Now.AddHours(-1).AddMinutes(-15)
            }
        };

        static ApiService()
        {
            var cfg = ConfigService.Current;
            _httpClient = new HttpClient
            {
                BaseAddress = new Uri(cfg.Server.BuildBaseUrl()),
                Timeout = TimeSpan.FromSeconds(cfg.Server.TimeoutSeconds)
            };
        }

        private static string Endpoint(string relativePath) => ConfigService.Current.Server.BuildEndpoint(relativePath);

        // --- ВСПОМОГАТЕЛЬНЫЕ МЕТОДЫ ДЛЯ СПРАВОЧНИКОВ И ОТОБРАЖЕНИЯ ---

        public static int GetOpenStatusId(IEnumerable<ReferenceDto> statuses)
        {
            var match = statuses.FirstOrDefault(s =>
                s.Name.Contains("открыт", StringComparison.OrdinalIgnoreCase) ||
                s.Name.Contains("нов", StringComparison.OrdinalIgnoreCase) ||
                s.Name.Contains("open", StringComparison.OrdinalIgnoreCase));
            return match?.Id ?? 1;
        }

        public static int GetInProgressStatusId(IEnumerable<ReferenceDto> statuses)
        {
            var match = statuses.FirstOrDefault(s =>
                s.Name.Contains("работ", StringComparison.OrdinalIgnoreCase) ||
                s.Name.Contains("progress", StringComparison.OrdinalIgnoreCase));
            return match?.Id ?? 2;
        }

        public static int GetClosedStatusId(IEnumerable<ReferenceDto> statuses)
        {
            var match = statuses.FirstOrDefault(s =>
                s.Name.Contains("закрыт", StringComparison.OrdinalIgnoreCase) ||
                s.Name.Contains("решен", StringComparison.OrdinalIgnoreCase) ||
                s.Name.Contains("closed", StringComparison.OrdinalIgnoreCase));
            return match?.Id ?? 3;
        }

        public static bool IsClosedStatus(int statusId, IEnumerable<ReferenceDto> statuses)
        {
            return statusId == GetClosedStatusId(statuses);
        }

        public static void EnrichComplaints(
            IEnumerable<ComplaintDto> complaints,
            IEnumerable<ReferenceDto> categories,
            IEnumerable<ReferenceDto> statuses)
        {
            var categoryMap = categories.ToDictionary(c => c.Id, c => c.Name);
            var statusMap = statuses.ToDictionary(s => s.Id, s => s.Name);
            int closedId = GetClosedStatusId(statuses);
            int inProgressId = GetInProgressStatusId(statuses);

            foreach (var ticket in complaints)
            {
                ticket.CategoryName = categoryMap.TryGetValue(ticket.CategoryId, out var catName)
                    ? catName
                    : $"Категория #{ticket.CategoryId}";

                ticket.StatusName = statusMap.TryGetValue(ticket.StatusId, out var statusName)
                    ? statusName
                    : $"Статус #{ticket.StatusId}";

                ticket.AuthorDisplay = UseMockData && _mockUsers.TryGetValue(ticket.AuthorId, out var username)
                    ? $"{username} (#{ticket.AuthorId})"
                    : $"Игрок #{ticket.AuthorId}";

                ticket.IsClosed = ticket.StatusId == closedId;

                if (ticket.IsClosed)
                {
                    ticket.StatusBadgeBackground = "#ECEFF1";
                    ticket.StatusBadgeForeground = "#607D8B";
                }
                else if (ticket.StatusId == inProgressId)
                {
                    ticket.StatusBadgeBackground = "#E8F4FD";
                    ticket.StatusBadgeForeground = "#3B82F6";
                }
                else
                {
                    ticket.StatusBadgeBackground = "#FFF0F5";
                    ticket.StatusBadgeForeground = "#E05A7A";
                }
            }
        }

        // --- 1. АВТОРИЗАЦИЯ И ТОКЕНЫ ---

        public async Task<UserDto?> LoginAsync(string username, string password)
        {
            if (UseMockData)
            {
                await Task.Delay(200);
                if (username.Equals("player", StringComparison.OrdinalIgnoreCase))
                {
                    return new UserDto { Id = 2, Username = "SakuraChan", Role = "Player" };
                }

                return new UserDto
                {
                    Id = 1,
                    Username = string.IsNullOrWhiteSpace(username) ? "Lulu" : username.Trim(),
                    Role = "Admin"
                };
            }

            var request = new AuthRequest { Username = username, Password = password };

            try
            {
                var response = await _httpClient.PostAsJsonAsync(Endpoint("auth"), request);

                if (response.IsSuccessStatusCode)
                {
                    var data = await response.Content.ReadFromJsonAsync<TokenResponseDto>(_jsonOptions);
                    if (data == null) return null;

                    _refreshToken = data.RefreshToken;
                    _accessToken = data.AccessToken;

                    if (string.IsNullOrEmpty(_accessToken) && !string.IsNullOrEmpty(_refreshToken))
                    {
                        await RefreshAccessTokenAsync();
                    }

                    return data.User;
                }

                return null;
            }
            catch (TaskCanceledException)
            {
                throw new Exception("Превышено время ожидания ответа от сервера.");
            }
            catch (Exception ex)
            {
                throw new Exception($"Ошибка подключения к серверу ({_httpClient.BaseAddress}): {ex.Message}");
            }
        }

        private async Task<bool> RefreshAccessTokenAsync()
        {
            if (string.IsNullOrEmpty(_refreshToken)) return false;

            var response = await _httpClient.PostAsJsonAsync(Endpoint("refresh"), new { token = _refreshToken });

            if (response.IsSuccessStatusCode)
            {
                var data = await response.Content.ReadFromJsonAsync<TokenResponseDto>(_jsonOptions);
                _accessToken = data?.AccessToken;
                return !string.IsNullOrEmpty(_accessToken);
            }

            _refreshToken = null;
            _accessToken = null;
            return false;
        }

        // --- 2. ПЕРЕХВАТЧИК ЗАПРОСОВ И РАЗБОР ОШИБОК ---

        private async Task<HttpResponseMessage> ExecuteWithRetryAsync(HttpMethod method, string endpoint, object? body = null)
        {
            HttpRequestMessage CreateRequest()
            {
                var req = new HttpRequestMessage(method, endpoint);
                if (body != null)
                    req.Content = JsonContent.Create(body);

                if (!string.IsNullOrEmpty(_accessToken))
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);

                return req;
            }

            try
            {
                var response = await _httpClient.SendAsync(CreateRequest());

                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();

                    if (errorContent.Contains("TOKEN_EXPIRED", StringComparison.OrdinalIgnoreCase))
                    {
                        bool isRefreshed = await RefreshAccessTokenAsync();
                        if (isRefreshed)
                        {
                            return await _httpClient.SendAsync(CreateRequest());
                        }

                        throw new UnauthorizedAccessException("Сессия истекла. Пожалуйста, авторизуйтесь заново.");
                    }
                }

                return response;
            }
            catch (TaskCanceledException)
            {
                throw new Exception("Сервер не ответил вовремя (таймаут соединения). Попробуйте ещё раз.");
            }
        }

        private async Task<ApiActionResult> ToActionResultAsync(HttpResponseMessage response)
        {
            if (response.IsSuccessStatusCode)
            {
                return ApiActionResult.Ok(response.StatusCode);
            }

            string rawBody = await response.Content.ReadAsStringAsync();
            string? errorCode = null;
            string? message = null;

            if (!string.IsNullOrWhiteSpace(rawBody))
            {
                try
                {
                    var errorDto = JsonSerializer.Deserialize<ApiErrorDto>(rawBody, _jsonOptions);
                    if (errorDto != null)
                    {
                        errorCode = errorDto.ErrorCode;
                        message = !string.IsNullOrWhiteSpace(errorDto.Error)
                            ? errorDto.Error
                            : errorDto.Message;
                    }
                }
                catch
                {
                    message = rawBody.Trim();
                }
            }

            if (string.IsNullOrWhiteSpace(message))
            {
                message = response.StatusCode switch
                {
                    HttpStatusCode.BadRequest => "Некорректные данные запроса (400).",
                    HttpStatusCode.Unauthorized => "Требуется авторизация (401).",
                    HttpStatusCode.Forbidden => "Отказано в доступе: недостаточно прав (403).",
                    HttpStatusCode.NotFound => "Запрошенная запись не найдена (404).",
                    HttpStatusCode.Conflict => "Конфликт данных: возможно, тикет уже изменил другой специалист (409).",
                    _ => $"Ошибка сервера ({(int)response.StatusCode} {response.ReasonPhrase})."
                };
            }

            return ApiActionResult.Fail(message, response.StatusCode, errorCode);
        }

        private static ComplaintDto CloneComplaint(ComplaintDto src) => new()
        {
            Id = src.Id,
            AuthorId = src.AuthorId,
            AssigneeId = src.AssigneeId,
            CategoryId = src.CategoryId,
            StatusId = src.StatusId,
            Description = src.Description,
            CreatedAt = src.CreatedAt
        };

        // --- 3. БИЗНЕС-ЛОГИКА (ЖАЛОБЫ, СТАТУСЫ, КАТЕГОРИИ) ---

        public async Task<List<ComplaintDto>> GetComplaintsAsync(int? authorId = null, int? categoryId = null, int? statusId = null)
        {
            if (UseMockData)
            {
                await Task.Delay(80);
                lock (_mockLock)
                {
                    IEnumerable<ComplaintDto> query = _mockComplaints;
                    if (authorId.HasValue) query = query.Where(c => c.AuthorId == authorId.Value);
                    if (categoryId.HasValue) query = query.Where(c => c.CategoryId == categoryId.Value);
                    if (statusId.HasValue) query = query.Where(c => c.StatusId == statusId.Value);

                    return query.OrderByDescending(c => c.CreatedAt).Select(CloneComplaint).ToList();
                }
            }

            string endpoint = Endpoint("complaints");
            var queryParams = new List<string>();

            if (authorId.HasValue) queryParams.Add($"authorId={authorId.Value}");
            if (categoryId.HasValue) queryParams.Add($"categoryId={categoryId.Value}");
            if (statusId.HasValue) queryParams.Add($"statusId={statusId.Value}");

            if (queryParams.Count > 0)
            {
                endpoint += "?" + string.Join("&", queryParams);
            }

            var response = await ExecuteWithRetryAsync(HttpMethod.Get, endpoint);
            if (!response.IsSuccessStatusCode)
            {
                var err = await ToActionResultAsync(response);
                throw new Exception(err.ErrorMessage);
            }

            return await response.Content.ReadFromJsonAsync<List<ComplaintDto>>(_jsonOptions) ?? new List<ComplaintDto>();
        }

        public async Task<ApiActionResult> CreateComplaintAsync(ComplaintDto newComplaint)
        {
            if (UseMockData)
            {
                await Task.Delay(120);
                lock (_mockLock)
                {
                    _mockComplaints.Add(new ComplaintDto
                    {
                        Id = _nextComplaintId++,
                        AuthorId = newComplaint.AuthorId,
                        AssigneeId = null,
                        CategoryId = newComplaint.CategoryId,
                        StatusId = newComplaint.StatusId > 0 ? newComplaint.StatusId : GetOpenStatusId(_mockStatuses),
                        Description = newComplaint.Description.Trim(),
                        CreatedAt = DateTime.Now
                    });
                }
                return ApiActionResult.Ok(HttpStatusCode.Created);
            }

            var response = await ExecuteWithRetryAsync(HttpMethod.Post, Endpoint("complaints"), newComplaint);
            return await ToActionResultAsync(response);
        }

        public async Task<ApiActionResult> UpdateComplaintStatusAsync(int complaintId, int newStatusId, bool unassignIfOpen = false)
        {
            if (UseMockData)
            {
                await Task.Delay(100);
                lock (_mockLock)
                {
                    var ticket = _mockComplaints.FirstOrDefault(c => c.Id == complaintId);
                    if (ticket == null)
                        return ApiActionResult.Fail("Тикет не найден или уже был удалён.", HttpStatusCode.NotFound);

                    if (!_mockStatuses.Any(s => s.Id == newStatusId))
                        return ApiActionResult.Fail("Указан недопустимый статус.", HttpStatusCode.BadRequest);

                    ticket.StatusId = newStatusId;

                    // При переводе в статус «Открыт» снимаем исполнителя, чтобы тикет вернулся в общую базу
                    if (unassignIfOpen || newStatusId == GetOpenStatusId(_mockStatuses))
                    {
                        ticket.AssigneeId = null;
                    }
                }
                return ApiActionResult.Ok();
            }

            var response = await ExecuteWithRetryAsync(HttpMethod.Put, Endpoint($"complaints/{complaintId}/status?statusId={newStatusId}"));
            var statusResult = await ToActionResultAsync(response);
            if (!statusResult.Success)
            {
                return statusResult;
            }

            // Если тикет переведён обратно в «Открыт», снимаем исполнителя на сервере
            if (unassignIfOpen)
            {
                var unassignResult = await UnassignComplaintAsync(complaintId);
                // Если на сервере маршрут DELETE /assign ещё не выделен отдельно (404/405), не ломаем смену статуса
                if (!unassignResult.Success &&
                    unassignResult.StatusCode != HttpStatusCode.NotFound &&
                    unassignResult.StatusCode != HttpStatusCode.MethodNotAllowed)
                {
                    return unassignResult;
                }
            }

            return statusResult;
        }

        public async Task<ApiActionResult> UnassignComplaintAsync(int complaintId)
        {
            if (UseMockData)
            {
                await Task.Delay(80);
                lock (_mockLock)
                {
                    var ticket = _mockComplaints.FirstOrDefault(c => c.Id == complaintId);
                    if (ticket == null)
                        return ApiActionResult.Fail("Тикет не найден или уже удалён.", HttpStatusCode.NotFound);

                    ticket.AssigneeId = null;
                }
                return ApiActionResult.Ok();
            }

            var response = await ExecuteWithRetryAsync(HttpMethod.Delete, Endpoint($"complaints/{complaintId}/assign"));
            return await ToActionResultAsync(response);
        }

        public async Task<ApiActionResult> AssignComplaintAsync(int complaintId, int adminId, int? inProgressStatusId = null)
        {
            if (UseMockData)
            {
                await Task.Delay(120);
                lock (_mockLock)
                {
                    var ticket = _mockComplaints.FirstOrDefault(c => c.Id == complaintId);
                    if (ticket == null)
                        return ApiActionResult.Fail("Тикет не найден или уже был удалён.", HttpStatusCode.NotFound);

                    if (ticket.AssigneeId.HasValue && ticket.AssigneeId.Value != adminId)
                        return ApiActionResult.Fail("Тикет уже взял в работу другой специалист.", HttpStatusCode.Conflict, "ALREADY_ASSIGNED");

                    if (IsClosedStatus(ticket.StatusId, _mockStatuses))
                        return ApiActionResult.Fail("Нельзя взять в работу уже закрытый тикет.", HttpStatusCode.Conflict, "TICKET_CLOSED");

                    ticket.AssigneeId = adminId;
                    ticket.StatusId = inProgressStatusId ?? GetInProgressStatusId(_mockStatuses);
                }
                return ApiActionResult.Ok();
            }

            var assignResponse = await ExecuteWithRetryAsync(HttpMethod.Put, Endpoint($"complaints/{complaintId}/assign?adminId={adminId}"));
            var assignResult = await ToActionResultAsync(assignResponse);
            if (!assignResult.Success)
            {
                return assignResult;
            }

            if (inProgressStatusId.HasValue)
            {
                var statusResult = await UpdateComplaintStatusAsync(complaintId, inProgressStatusId.Value);
                if (!statusResult.Success)
                {
                    return statusResult;
                }
            }

            return assignResult;
        }

        public async Task<ApiActionResult> DeleteComplaintAsync(int complaintId)
        {
            if (UseMockData)
            {
                await Task.Delay(100);
                lock (_mockLock)
                {
                    var ticket = _mockComplaints.FirstOrDefault(c => c.Id == complaintId);
                    if (ticket == null)
                        return ApiActionResult.Fail("Тикет не найден или уже удалён.", HttpStatusCode.NotFound);

                    _mockComplaints.Remove(ticket);
                    _mockComments.RemoveAll(c => c.ComplaintId == complaintId);
                }
                return ApiActionResult.Ok(HttpStatusCode.NoContent);
            }

            var response = await ExecuteWithRetryAsync(HttpMethod.Delete, Endpoint($"complaints/{complaintId}"));
            return await ToActionResultAsync(response);
        }

        public async Task<List<ReferenceDto>> GetCategoriesAsync()
        {
            if (UseMockData)
            {
                await Task.Delay(60);
                return _mockCategories.Select(c => new ReferenceDto { Id = c.Id, Name = c.Name }).ToList();
            }

            var response = await ExecuteWithRetryAsync(HttpMethod.Get, Endpoint("categories"));
            if (!response.IsSuccessStatusCode)
            {
                var err = await ToActionResultAsync(response);
                throw new Exception(err.ErrorMessage);
            }

            return await response.Content.ReadFromJsonAsync<List<ReferenceDto>>(_jsonOptions) ?? new List<ReferenceDto>();
        }

        public async Task<List<ReferenceDto>> GetStatusesAsync()
        {
            if (UseMockData)
            {
                await Task.Delay(60);
                return _mockStatuses.Select(s => new ReferenceDto { Id = s.Id, Name = s.Name }).ToList();
            }

            var response = await ExecuteWithRetryAsync(HttpMethod.Get, Endpoint("statuses"));
            if (!response.IsSuccessStatusCode)
            {
                var err = await ToActionResultAsync(response);
                throw new Exception(err.ErrorMessage);
            }

            return await response.Content.ReadFromJsonAsync<List<ReferenceDto>>(_jsonOptions) ?? new List<ReferenceDto>();
        }

        // --- 4. РАБОТА С ЧАТОМ (КОММЕНТАРИИ) ---

        public async Task<List<CommentDto>> GetCommentsAsync(int complaintId)
        {
            if (UseMockData)
            {
                await Task.Delay(60);
                lock (_mockLock)
                {
                    return _mockComments
                        .Where(c => c.ComplaintId == complaintId)
                        .OrderBy(c => c.CreatedAt)
                        .Select(c => new CommentDto
                        {
                            Id = c.Id,
                            ComplaintId = c.ComplaintId,
                            AuthorId = c.AuthorId,
                            Content = c.Content,
                            CreatedAt = c.CreatedAt
                        })
                        .ToList();
                }
            }

            var response = await ExecuteWithRetryAsync(HttpMethod.Get, Endpoint($"complaints/{complaintId}/comments"));
            if (!response.IsSuccessStatusCode)
            {
                var err = await ToActionResultAsync(response);
                throw new Exception(err.ErrorMessage);
            }

            return await response.Content.ReadFromJsonAsync<List<CommentDto>>(_jsonOptions) ?? new List<CommentDto>();
        }

        public async Task<ApiActionResult> SendCommentAsync(CommentDto comment)
        {
            if (UseMockData)
            {
                await Task.Delay(90);
                lock (_mockLock)
                {
                    var ticket = _mockComplaints.FirstOrDefault(c => c.Id == comment.ComplaintId);
                    if (ticket == null)
                        return ApiActionResult.Fail("Тикет не найден или был удалён.", HttpStatusCode.NotFound);

                    if (IsClosedStatus(ticket.StatusId, _mockStatuses))
                        return ApiActionResult.Fail("Нельзя отправить сообщение в закрытый тикет.", HttpStatusCode.Conflict, "TICKET_CLOSED");

                    _mockComments.Add(new CommentDto
                    {
                        Id = _nextCommentId++,
                        ComplaintId = comment.ComplaintId,
                        AuthorId = comment.AuthorId,
                        Content = comment.Content.Trim(),
                        CreatedAt = DateTime.Now
                    });
                }
                return ApiActionResult.Ok(HttpStatusCode.Created);
            }

            var response = await ExecuteWithRetryAsync(HttpMethod.Post, Endpoint($"complaints/{comment.ComplaintId}/comments"), comment);
            return await ToActionResultAsync(response);
        }
    }
}
