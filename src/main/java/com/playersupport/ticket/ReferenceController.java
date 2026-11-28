package com.playersupport.ticket;

import java.util.List;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.web.bind.annotation.GetMapping;
import org.springframework.web.bind.annotation.RequestMapping;
import org.springframework.web.bind.annotation.RestController;

@RestController
@RequestMapping("/app")
class ReferenceController {
    private final JdbcClient database;

    ReferenceController(JdbcClient database) {
        this.database = database;
    }

    record Reference(int id, String name) {}

    @GetMapping("/categories")
    List<Reference> categories() {
        return database.sql("SELECT id, name FROM categories ORDER BY id").query(Reference.class).list();
    }

    @GetMapping("/statuses")
    List<Reference> statuses() {
        return database.sql("SELECT id, name FROM statuses ORDER BY id").query(Reference.class).list();
    }
}
