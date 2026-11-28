package com.playersupport.auth;

import com.playersupport.api.ApiException;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.security.SecureRandom;
import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.time.OffsetDateTime;
import java.time.ZoneOffset;
import java.util.Base64;
import java.util.HexFormat;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.http.HttpStatus;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.security.crypto.password.PasswordEncoder;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;

@Service
public class AuthService {
    private static final SecureRandom RANDOM = new SecureRandom();
    private static final String ACCESS = "ACCESS";
    private static final String REFRESH = "REFRESH";

    private final JdbcClient database;
    private final PasswordEncoder passwords;
    private final Clock clock;
    private final Duration accessTtl;
    private final Duration refreshTtl;
    private final String dummyHash;

    AuthService(JdbcClient database, PasswordEncoder passwords, Clock clock,
                @Value("${support.auth.access-ttl}") Duration accessTtl,
                @Value("${support.auth.refresh-ttl}") Duration refreshTtl) {
        if (accessTtl.isNegative() || accessTtl.isZero() || refreshTtl.compareTo(accessTtl) <= 0) {
            throw new IllegalArgumentException("Token lifetimes must satisfy 0 < access TTL < refresh TTL");
        }
        this.database = database;
        this.passwords = passwords;
        this.clock = clock;
        this.accessTtl = accessTtl;
        this.refreshTtl = refreshTtl;
        this.dummyHash = passwords.encode(randomToken());
    }

    public record Tokens(String accessToken, String refreshToken, Account user) {}
    private record Credentials(Account account, String passwordHash) {}
    private record StoredToken(Account account, Instant expiresAt) {}

    @Transactional
    public Tokens login(String username, String password) {
        var credentials = database.sql("""
                SELECT id, username, role, password_hash
                FROM accounts WHERE lower(username) = lower(:username)
                """)
                .param("username", username.strip())
                .query((rs, row) -> new Credentials(new Account(rs.getInt("id"),
                        rs.getString("username"), rs.getString("role")), rs.getString("password_hash")))
                .optional();
        String hash = credentials.map(Credentials::passwordHash).orElse(dummyHash);
        if (password.getBytes(StandardCharsets.UTF_8).length > 72
                || !passwords.matches(password, hash) || credentials.isEmpty()) {
            throw new ApiException(HttpStatus.UNAUTHORIZED, "INVALID_CREDENTIALS", "Неверный логин или пароль.");
        }

        Account account = credentials.orElseThrow().account();
        Instant now = clock.instant();
        database.sql("""
                DELETE FROM auth_tokens WHERE account_id = :account AND expires_at < :cutoff
                """)
                .param("account", account.id())
                .param("cutoff", now.minus(Duration.ofDays(1)).atOffset(ZoneOffset.UTC))
                .update();

        String refresh = issue(account, REFRESH, now.plus(refreshTtl));
        String access = issue(account, ACCESS, now.plus(accessTtl));
        return new Tokens(access, refresh, account);
    }

    @Transactional
    public String refresh(String token) {
        StoredToken stored = find(token, REFRESH);
        Instant now = clock.instant();
        if (!stored.expiresAt().isAfter(now)) {
            throw new ApiException(HttpStatus.UNAUTHORIZED, "REFRESH_EXPIRED", "Сессия истекла. Войдите заново.");
        }
        Instant accessExpiry = now.plus(accessTtl);
        if (accessExpiry.isAfter(stored.expiresAt())) {
            accessExpiry = stored.expiresAt();
        }
        return issue(stored.account(), ACCESS, accessExpiry);
    }

    @Transactional(readOnly = true)
    public Account authenticate(String token) {
        StoredToken stored = find(token, ACCESS);
        if (!stored.expiresAt().isAfter(clock.instant())) {
            throw new ApiException(HttpStatus.UNAUTHORIZED, "TOKEN_EXPIRED", "Срок действия токена истёк.");
        }
        return stored.account();
    }

    private StoredToken find(String token, String kind) {
        return database.sql("""
                SELECT a.id, a.username, a.role, t.expires_at
                FROM auth_tokens t JOIN accounts a ON a.id = t.account_id
                WHERE t.digest = :digest AND t.kind = :kind
                """)
                .param("digest", digest(token))
                .param("kind", kind)
                .query((rs, row) -> new StoredToken(
                        new Account(rs.getInt("id"), rs.getString("username"), rs.getString("role")),
                        rs.getObject("expires_at", OffsetDateTime.class).toInstant()))
                .optional()
                .orElseThrow(() -> new ApiException(HttpStatus.UNAUTHORIZED, "INVALID_TOKEN", "Недействительный токен."));
    }

    private String issue(Account account, String kind, Instant expiresAt) {
        String token = randomToken();
        database.sql("""
                INSERT INTO auth_tokens (digest, account_id, kind, expires_at)
                VALUES (:digest, :account, :kind, :expires)
                """)
                .param("digest", digest(token))
                .param("account", account.id())
                .param("kind", kind)
                .param("expires", expiresAt.atOffset(ZoneOffset.UTC))
                .update();
        return token;
    }

    private static String randomToken() {
        byte[] bytes = new byte[32];
        RANDOM.nextBytes(bytes);
        return Base64.getUrlEncoder().withoutPadding().encodeToString(bytes);
    }

    private static String digest(String token) {
        try {
            return HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256")
                    .digest(token.getBytes(StandardCharsets.UTF_8)));
        } catch (NoSuchAlgorithmException error) {
            throw new IllegalStateException(error);
        }
    }
}
