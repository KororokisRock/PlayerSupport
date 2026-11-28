package com.playersupport.demo;

import com.playersupport.auth.Account;
import java.util.List;
import org.springframework.boot.ApplicationArguments;
import org.springframework.boot.ApplicationRunner;
import org.springframework.core.io.ClassPathResource;
import org.springframework.jdbc.core.ConnectionCallback;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.jdbc.datasource.init.ScriptUtils;
import org.springframework.security.crypto.password.PasswordEncoder;
import org.springframework.stereotype.Component;
import org.springframework.transaction.annotation.Transactional;

@Component
class DemoData implements ApplicationRunner {
    private static final List<String> PLAYERS = List.of("player1", "player2", "player3");
    private static final List<String> SPECIALISTS = List.of("specialist1", "specialist2");
    private static final String DEMO_PASSWORD = "0000";

    private final JdbcTemplate database;
    private final PasswordEncoder passwords;

    DemoData(JdbcTemplate database, PasswordEncoder passwords) {
        this.database = database;
        this.passwords = passwords;
    }

    @Override
    @Transactional
    public void run(ApplicationArguments arguments) {
        database.execute("LOCK TABLE accounts IN SHARE ROW EXCLUSIVE MODE");
        if (Boolean.TRUE.equals(database.queryForObject("SELECT EXISTS (SELECT 1 FROM accounts)", Boolean.class))) {
            return;
        }

        for (String player : PLAYERS) {
            addAccount(player, Account.PLAYER);
        }
        for (String specialist : SPECIALISTS) {
            addAccount(specialist, Account.SPECIALIST);
        }

        database.execute((ConnectionCallback<Void>) connection -> {
            ScriptUtils.executeSqlScript(connection, new ClassPathResource("demo/tickets.sql"));
            return null;
        });
    }

    private void addAccount(String username, String role) {
        database.update("INSERT INTO accounts (username, password_hash, role) VALUES (?, ?, ?)",
                username, passwords.encode(DEMO_PASSWORD), role);
    }
}
