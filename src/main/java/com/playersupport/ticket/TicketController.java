package com.playersupport.ticket;

import com.fasterxml.jackson.annotation.JsonIgnoreProperties;
import com.playersupport.auth.Account;
import jakarta.validation.Valid;
import jakarta.validation.constraints.NotBlank;
import jakarta.validation.constraints.NotNull;
import jakarta.validation.constraints.Positive;
import jakarta.validation.constraints.Size;
import java.util.List;
import org.springframework.http.HttpStatus;
import org.springframework.security.core.annotation.AuthenticationPrincipal;
import org.springframework.web.bind.annotation.DeleteMapping;
import org.springframework.web.bind.annotation.GetMapping;
import org.springframework.web.bind.annotation.PathVariable;
import org.springframework.web.bind.annotation.PostMapping;
import org.springframework.web.bind.annotation.PutMapping;
import org.springframework.web.bind.annotation.RequestBody;
import org.springframework.web.bind.annotation.RequestMapping;
import org.springframework.web.bind.annotation.RequestParam;
import org.springframework.web.bind.annotation.ResponseStatus;
import org.springframework.web.bind.annotation.RestController;

@RestController
@RequestMapping("/app/complaints")
class TicketController {
    private final TicketService tickets;

    TicketController(TicketService tickets) {
        this.tickets = tickets;
    }

    @JsonIgnoreProperties(ignoreUnknown = true)
    record CreateRequest(@NotNull @Positive Integer categoryId, @NotBlank @Size(max = 4000) String description) {}
    @JsonIgnoreProperties(ignoreUnknown = true)
    record CommentRequest(@NotBlank @Size(max = 4000) String content) {}

    @GetMapping
    List<TicketService.Ticket> list(@AuthenticationPrincipal Account account,
                                   @RequestParam(required = false) Integer authorId,
                                   @RequestParam(required = false) Integer categoryId,
                                   @RequestParam(required = false) Integer statusId) {
        return tickets.list(account, authorId, categoryId, statusId);
    }

    @PostMapping
    @ResponseStatus(HttpStatus.CREATED)
    TicketService.Ticket create(@AuthenticationPrincipal Account account, @Valid @RequestBody CreateRequest request) {
        return tickets.create(account, request.categoryId(), request.description());
    }

    @PutMapping("/{id}/assign")
    @ResponseStatus(HttpStatus.NO_CONTENT)
    void assign(@AuthenticationPrincipal Account account, @PathVariable int id, @RequestParam int adminId) {
        tickets.assign(account, id, adminId);
    }

    @DeleteMapping("/{id}/assign")
    @ResponseStatus(HttpStatus.NO_CONTENT)
    void unassign(@AuthenticationPrincipal Account account, @PathVariable int id) {
        tickets.unassign(account, id);
    }

    @PutMapping("/{id}/status")
    @ResponseStatus(HttpStatus.NO_CONTENT)
    void status(@AuthenticationPrincipal Account account, @PathVariable int id, @RequestParam int statusId) {
        tickets.updateStatus(account, id, statusId);
    }

    @DeleteMapping("/{id}")
    @ResponseStatus(HttpStatus.NO_CONTENT)
    void delete(@AuthenticationPrincipal Account account, @PathVariable int id) {
        tickets.delete(account, id);
    }

    @GetMapping("/{id}/comments")
    List<TicketService.Comment> comments(@AuthenticationPrincipal Account account, @PathVariable int id) {
        return tickets.comments(account, id);
    }

    @PostMapping("/{id}/comments")
    @ResponseStatus(HttpStatus.CREATED)
    TicketService.Comment comment(@AuthenticationPrincipal Account account, @PathVariable int id,
                                  @Valid @RequestBody CommentRequest request) {
        return tickets.addComment(account, id, request.content());
    }
}
