WITH fixtures (player, specialist, category, status, days_ago, description) AS (
    VALUES
        ('player1', NULL,          4, 1, 1, 'После последнего обновления игра зависает при загрузке карты.'),
        ('player1', 'specialist1', 1, 2, 3, 'В матче соперник несколько раз стрелял через стены. Есть запись.'),
        ('player1', 'specialist2', 3, 3, 7, 'После оплаты сезонный пропуск не появился в аккаунте.'),
        ('player2', NULL,          2, 1, 1, 'В командном чате игрок постоянно оскорбляет новичков.'),
        ('player2', 'specialist2', 4, 2, 4, 'В режиме тренировки после смены оружия пропадает прицел.'),
        ('player2', 'specialist1', 4, 3, 8, 'В финале матча игра вылетала при открытии таблицы результатов.'),
        ('player3', NULL,          3, 1, 2, 'В истории оплаты отображаются два списания за один набор.'),
        ('player3', 'specialist1', 2, 2, 5, 'После матча игрок прислал несколько оскорбительных сообщений.'),
        ('player3', 'specialist2', 1, 3, 9, 'На записи матча персонаж соперника двигался заметно быстрее остальных.')
)
INSERT INTO complaints (author_id, assignee_id, category_id, status_id, description, created_at)
SELECT player.id, specialist.id, fixture.category, fixture.status, fixture.description,
       CURRENT_TIMESTAMP - fixture.days_ago * INTERVAL '1 day'
FROM fixtures fixture
JOIN accounts player ON player.username = fixture.player
LEFT JOIN accounts specialist ON specialist.username = fixture.specialist
ORDER BY fixture.player, fixture.status;

WITH conversations (player, status, player_first, specialist_first, player_second, specialist_second) AS (
    VALUES
        ('player1', 2, 'Сохранил запись, подозрительный момент на 04:27.',
         'Спасибо. Пришлите также номер матча из истории игр.',
         'Номер матча PS-1027, карта «Депо».',
         'Нашли нужный матч. Проверяем запись и игровые события.'),
        ('player1', 3, 'Платёж прошёл вчера вечером, в игре пропуска всё ещё нет.',
         'Укажите номер заказа из письма с подтверждением.',
         'Номер заказа ORD-4102.',
         'Пропуск начислен. Он появится после следующего входа в игру.'),
        ('player2', 2, 'Прицел пропадает только после второй смены оружия.',
         'Подскажите разрешение экрана и версию игры.',
         '1920×1080, версия 2.14. В обычном матче прицел на месте.',
         'Воспроизвели проблему в тренировке и передали её разработчикам.'),
        ('player2', 3, 'Вылет повторился трижды после нажатия Tab.',
         'Проверьте, включено ли наложение поверх игры.',
         'Да, наложение было включено. После отключения вылетов нет.',
         'Отметили обходной вариант и закрываем обращение. Спасибо за проверку!'),
        ('player3', 2, 'Сообщения пришли в личный чат сразу после матча.',
         'Пришлите ник отправителя и время, когда пришло первое сообщение.',
         'Ник NorthFox, первое сообщение было около 21:40.',
         'Зафиксировали данные и проверяем историю чата.'),
        ('player3', 3, 'Подозрительное ускорение видно после второго раунда.',
         'Проверим запись и сопоставим движение с событиями матча.',
         'Отметил отрезок с 07:10 до 07:36.',
         'Проверку завершили. Спасибо, что указали точный отрезок.')
)
INSERT INTO comments (complaint_id, author_id, content, created_at)
SELECT ticket.id, message.author_id, message.content,
       ticket.created_at + message.position * INTERVAL '4 minutes'
FROM conversations chat
JOIN accounts player ON player.username = chat.player
JOIN complaints ticket ON ticket.author_id = player.id AND ticket.status_id = chat.status
CROSS JOIN LATERAL (
    VALUES
        (1, ticket.author_id, chat.player_first),
        (2, ticket.assignee_id, chat.specialist_first),
        (3, ticket.author_id, chat.player_second),
        (4, ticket.assignee_id, chat.specialist_second)
) AS message (position, author_id, content)
ORDER BY ticket.id, message.position;
