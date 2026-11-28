package com.playersupport.ticket;

import com.playersupport.api.ApiException;
import com.playersupport.auth.Account;
import java.sql.ResultSet;
import java.sql.SQLException;
import java.sql.Types;
import java.time.Instant;
import java.time.OffsetDateTime;
import java.util.List;
import java.util.Objects;
import org.springframework.http.HttpStatus;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;

@Service
class TicketService {
    private static final int OPEN = 1;
    private static final int IN_PROGRESS = 2;
    private static final int CLOSED = 3;

    private final JdbcClient database;

    TicketService(JdbcClient database) {
        this.database = database;
    }

    record Ticket(int id, int authorId, Integer assigneeId, int categoryId,
                  int statusId, String description, Instant createdAt) {}
    record Comment(int id, int complaintId, int authorId, String content, Instant createdAt) {}

    @Transactional(readOnly = true)
    public List<Ticket> list(Account account, Integer author, Integer category, Integer status) {
        if (!account.specialist() && author != null && author != account.id()) {
            throw forbidden();
        }
        Integer visibleAuthor = account.specialist() ? author : Integer.valueOf(account.id());
        return database.sql("""
                SELECT * FROM complaints
                WHERE author_id = COALESCE(:author, author_id)
                  AND category_id = COALESCE(:category, category_id)
                  AND status_id = COALESCE(:status, status_id)
                ORDER BY created_at DESC, id DESC
                """)
                .param("author", visibleAuthor, Types.INTEGER)
                .param("category", category, Types.INTEGER)
                .param("status", status, Types.INTEGER)
                .query(TicketService::mapTicket)
                .list();
    }

    @Transactional
    public Ticket create(Account account, int category, String description) {
        boolean exists = database.sql("SELECT EXISTS (SELECT 1 FROM categories WHERE id = :id)")
                .param("id", category).query(Boolean.class).single();
        if (!exists) {
            throw new ApiException(HttpStatus.BAD_REQUEST, "INVALID_CATEGORY", "Категория не найдена.");
        }
        return database.sql("""
                INSERT INTO complaints (author_id, category_id, status_id, description)
                VALUES (:author, :category, :status, :description)
                RETURNING *
                """)
                .param("author", account.id())
                .param("category", category)
                .param("status", OPEN)
                .param("description", description.strip())
                .query(TicketService::mapTicket)
                .single();
    }

    @Transactional
    public void assign(Account account, int id, int specialistId) {
        requireSpecialist(account);
        if (specialistId != account.id()) {
            throw forbidden();
        }
        Ticket ticket = lock(id);
        if (ticket.statusId() == CLOSED) {
            throw closed();
        }
        if (ticket.assigneeId() != null && !isAssignee(ticket, account)) {
            throw new ApiException(HttpStatus.CONFLICT, "ALREADY_ASSIGNED", "Тикет уже взял другой специалист.");
        }
        changeState(id, IN_PROGRESS, account.id());
    }

    @Transactional
    public void unassign(Account account, int id) {
        requireSpecialist(account);
        Ticket ticket = lock(id);
        if (ticket.statusId() == OPEN) {
            return;
        }
        if (ticket.statusId() == CLOSED) {
            throw closed();
        }
        if (!isAssignee(ticket, account)) {
            throw forbidden();
        }
        changeState(id, OPEN, null);
    }

    @Transactional
    public void updateStatus(Account account, int id, int status) {
        requireSpecialist(account);
        if (status < OPEN || status > CLOSED) {
            throw new ApiException(HttpStatus.BAD_REQUEST, "INVALID_STATUS", "Указан недопустимый статус.");
        }
        Ticket ticket = lock(id);
        if (status == OPEN) {
            if (ticket.statusId() == CLOSED || isAssignee(ticket, account)) {
                changeState(id, OPEN, null);
            } else if (ticket.statusId() != OPEN) {
                throw forbidden();
            }
            return;
        }
        if (ticket.assigneeId() == null) {
            throw new ApiException(HttpStatus.CONFLICT, "NOT_ASSIGNED", "Сначала возьмите тикет в работу.");
        }
        if (!isAssignee(ticket, account)) {
            throw forbidden();
        }
        if (ticket.statusId() == CLOSED && status == IN_PROGRESS) {
            throw closed();
        }
        if (ticket.statusId() != status) {
            changeState(id, status, account.id());
        }
    }

    @Transactional
    public void delete(Account account, int id) {
        Ticket ticket = lock(id);
        if (ticket.authorId() != account.id() && !account.specialist()) {
            throw notFound();
        }
        database.sql("DELETE FROM complaints WHERE id = :id").param("id", id).update();
    }

    @Transactional(readOnly = true)
    public List<Comment> comments(Account account, int id) {
        Ticket ticket = find(id, false);
        requireChatAccess(ticket, account);
        return database.sql("""
                SELECT * FROM comments WHERE complaint_id = :id ORDER BY created_at, id
                """)
                .param("id", id)
                .query(TicketService::mapComment)
                .list();
    }

    @Transactional
    public Comment addComment(Account account, int id, String content) {
        Ticket ticket = lock(id);
        requireChatAccess(ticket, account);
        if (ticket.statusId() == CLOSED) {
            throw closed();
        }
        return database.sql("""
                INSERT INTO comments (complaint_id, author_id, content)
                VALUES (:ticket, :author, :content)
                RETURNING *
                """)
                .param("ticket", id)
                .param("author", account.id())
                .param("content", content.strip())
                .query(TicketService::mapComment)
                .single();
    }

    private Ticket lock(int id) {
        return find(id, true);
    }

    private Ticket find(int id, boolean lock) {
        String sql = lock ? "SELECT * FROM complaints WHERE id = :id FOR UPDATE"
                : "SELECT * FROM complaints WHERE id = :id";
        return database.sql(sql).param("id", id).query(TicketService::mapTicket)
                .optional().orElseThrow(TicketService::notFound);
    }

    private void changeState(int id, int status, Integer assignee) {
        database.sql("""
                UPDATE complaints SET status_id = :status, assignee_id = :assignee
                WHERE id = :id
                """)
                .param("id", id)
                .param("status", status)
                .param("assignee", assignee, Types.INTEGER)
                .update();
    }

    private static boolean isAssignee(Ticket ticket, Account account) {
        return Objects.equals(ticket.assigneeId(), account.id());
    }

    private static void requireSpecialist(Account account) {
        if (!account.specialist()) {
            throw forbidden();
        }
    }

    private static void requireChatAccess(Ticket ticket, Account account) {
        if (ticket.authorId() == account.id() || isAssignee(ticket, account)) {
            return;
        }
        if (account.specialist()) {
            throw forbidden();
        }
        throw notFound();
    }

    private static ApiException forbidden() {
        return new ApiException(HttpStatus.FORBIDDEN, "FORBIDDEN", "Недостаточно прав.");
    }

    private static ApiException notFound() {
        return new ApiException(HttpStatus.NOT_FOUND, "TICKET_NOT_FOUND", "Тикет не найден.");
    }

    private static ApiException closed() {
        return new ApiException(HttpStatus.CONFLICT, "TICKET_CLOSED", "Тикет закрыт.");
    }

    private static Ticket mapTicket(ResultSet row, int index) throws SQLException {
        return new Ticket(row.getInt("id"), row.getInt("author_id"),
                row.getObject("assignee_id", Integer.class), row.getInt("category_id"),
                row.getInt("status_id"), row.getString("description"),
                row.getObject("created_at", OffsetDateTime.class).toInstant());
    }

    private static Comment mapComment(ResultSet row, int index) throws SQLException {
        return new Comment(row.getInt("id"), row.getInt("complaint_id"), row.getInt("author_id"),
                row.getString("content"), row.getObject("created_at", OffsetDateTime.class).toInstant());
    }
}
