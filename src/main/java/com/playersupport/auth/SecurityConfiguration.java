package com.playersupport.auth;

import com.playersupport.api.ApiErrors.ErrorBody;
import com.playersupport.api.ApiException;
import jakarta.servlet.FilterChain;
import jakarta.servlet.ServletException;
import jakarta.servlet.http.HttpServletRequest;
import jakarta.servlet.http.HttpServletResponse;
import java.io.IOException;
import java.time.Clock;
import java.util.List;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.http.HttpMethod;
import org.springframework.http.MediaType;
import org.springframework.security.authentication.UsernamePasswordAuthenticationToken;
import org.springframework.security.config.annotation.web.builders.HttpSecurity;
import org.springframework.security.config.annotation.web.configurers.AbstractHttpConfigurer;
import org.springframework.security.config.http.SessionCreationPolicy;
import org.springframework.security.core.authority.SimpleGrantedAuthority;
import org.springframework.security.core.context.SecurityContextHolder;
import org.springframework.security.crypto.bcrypt.BCryptPasswordEncoder;
import org.springframework.security.crypto.password.PasswordEncoder;
import org.springframework.security.web.SecurityFilterChain;
import org.springframework.security.web.authentication.AnonymousAuthenticationFilter;
import org.springframework.web.filter.OncePerRequestFilter;
import tools.jackson.databind.json.JsonMapper;

@Configuration(proxyBeanMethods = false)
class SecurityConfiguration {
    @Bean
    Clock clock() {
        return Clock.systemUTC();
    }

    @Bean
    PasswordEncoder passwordEncoder() {
        return new BCryptPasswordEncoder();
    }

    @Bean
    SecurityFilterChain apiSecurity(HttpSecurity http, AuthService auth, JsonMapper json) throws Exception {
        return http
                .csrf(AbstractHttpConfigurer::disable)
                .httpBasic(AbstractHttpConfigurer::disable)
                .formLogin(AbstractHttpConfigurer::disable)
                .logout(AbstractHttpConfigurer::disable)
                .requestCache(AbstractHttpConfigurer::disable)
                .sessionManagement(session -> session.sessionCreationPolicy(SessionCreationPolicy.STATELESS))
                .authorizeHttpRequests(requests -> requests
                        .requestMatchers(HttpMethod.GET, "/actuator/health", "/actuator/health/readiness").permitAll()
                        .requestMatchers(HttpMethod.POST, "/app/auth", "/app/refresh").permitAll()
                        .requestMatchers("/app/**").authenticated()
                        .anyRequest().denyAll())
                .exceptionHandling(errors -> errors
                        .authenticationEntryPoint((req, res, error) ->
                                writeError(json, res, 401, "UNAUTHORIZED", "Требуется авторизация."))
                        .accessDeniedHandler((req, res, error) ->
                                writeError(json, res, 403, "FORBIDDEN", "Недостаточно прав.")))
                .addFilterBefore(new BearerFilter(auth, json), AnonymousAuthenticationFilter.class)
                .build();
    }

    private static void writeError(JsonMapper json, HttpServletResponse response, int status,
                                   String code, String message) throws IOException {
        response.setStatus(status);
        response.setContentType(MediaType.APPLICATION_JSON_VALUE);
        if (status == 401) {
            response.setHeader("WWW-Authenticate", "Bearer");
        }
        json.writeValue(response.getOutputStream(), new ErrorBody(code, message));
    }

    private static class BearerFilter extends OncePerRequestFilter {
        private final AuthService auth;
        private final JsonMapper json;

        BearerFilter(AuthService auth, JsonMapper json) {
            this.auth = auth;
            this.json = json;
        }

        @Override
        protected boolean shouldNotFilter(HttpServletRequest request) {
            return switch (request.getServletPath()) {
                case "/app/auth", "/app/refresh", "/actuator/health", "/actuator/health/readiness" -> true;
                default -> false;
            };
        }

        @Override
        protected void doFilterInternal(HttpServletRequest request, HttpServletResponse response,
                                        FilterChain chain) throws ServletException, IOException {
            String header = request.getHeader("Authorization");
            if (header == null || !header.regionMatches(true, 0, "Bearer ", 0, 7)) {
                chain.doFilter(request, response);
                return;
            }
            Account account;
            try {
                account = auth.authenticate(header.substring(7).strip());
            } catch (ApiException error) {
                writeError(json, response, error.status().value(), error.code(), error.getMessage());
                return;
            }
            var context = SecurityContextHolder.createEmptyContext();
            context.setAuthentication(UsernamePasswordAuthenticationToken.authenticated(
                    account, null, List.of(new SimpleGrantedAuthority("ROLE_" + account.role()))));
            SecurityContextHolder.setContext(context);
            chain.doFilter(request, response);
        }
    }
}
