package com.playersupport.auth;

import jakarta.validation.Valid;
import jakarta.validation.constraints.NotBlank;
import jakarta.validation.constraints.Size;
import org.springframework.web.bind.annotation.PostMapping;
import org.springframework.web.bind.annotation.RequestBody;
import org.springframework.web.bind.annotation.RequestMapping;
import org.springframework.web.bind.annotation.RestController;

@RestController
@RequestMapping("/app")
class AuthController {
    private final AuthService auth;

    AuthController(AuthService auth) {
        this.auth = auth;
    }

    record Credentials(
            @NotBlank @Size(max = 64) String username,
            @NotBlank @Size(max = 72) String password) {}
    record RefreshRequest(@NotBlank @Size(max = 128) String token) {}
    record AccessResponse(String accessToken) {}

    @PostMapping("/auth")
    AuthService.Tokens login(@Valid @RequestBody Credentials request) {
        return auth.login(request.username(), request.password());
    }

    @PostMapping("/refresh")
    AccessResponse refresh(@Valid @RequestBody RefreshRequest request) {
        return new AccessResponse(auth.refresh(request.token()));
    }
}
