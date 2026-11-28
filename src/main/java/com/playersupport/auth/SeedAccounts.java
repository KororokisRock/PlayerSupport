package com.playersupport.auth;

import java.nio.charset.StandardCharsets;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.boot.ApplicationArguments;
import org.springframework.boot.ApplicationRunner;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.security.crypto.password.PasswordEncoder;
import org.springframework.stereotype.Component;
import org.springframework.transaction.annotation.Transactional;

@Component
class SeedAccounts implements ApplicationRunner {
    private final JdbcClient database;
    private final PasswordEncoder passwords;
    private final String playerName;
    private final String playerPassword;
    private final String specialistName;
    private final String specialistPassword;

    SeedAccounts(JdbcClient database, PasswordEncoder passwords,
                 @Value("${support.seed.player.username}") String playerName,
                 @Value("${support.seed.player.password}") String playerPassword,
                 @Value("${support.seed.specialist.username}") String specialistName,
                 @Value("${support.seed.specialist.password}") String specialistPassword) {
        this.database = database;
        this.passwords = passwords;
        this.playerName = playerName;
        this.playerPassword = playerPassword;
        this.specialistName = specialistName;
        this.specialistPassword = specialistPassword;
    }

    @Override
    @Transactional
    public void run(ApplicationArguments args) {
        if (!playerPassword.isEmpty() && !specialistPassword.isEmpty()
                && playerName.strip().equalsIgnoreCase(specialistName.strip())) {
            throw new IllegalArgumentException("Test accounts need distinct usernames");
        }
        provision(playerName, playerPassword, Account.PLAYER);
        provision(specialistName, specialistPassword, Account.SPECIALIST);
    }

    private void provision(String username, String password, String role) {
        if (password.isEmpty()) {
            return;
        }
        String name = username.strip();
        if (name.isEmpty() || name.length() > 64 || password.isBlank()
                || password.getBytes(StandardCharsets.UTF_8).length > 72) {
            throw new IllegalArgumentException("Invalid test account credentials for " + role);
        }
        database.sql("""
                INSERT INTO accounts (username, password_hash, role)
                VALUES (:username, :hash, :role)
                ON CONFLICT (lower(username)) DO NOTHING
                """)
                .param("username", name)
                .param("hash", passwords.encode(password))
                .param("role", role)
                .update();
    }
}
