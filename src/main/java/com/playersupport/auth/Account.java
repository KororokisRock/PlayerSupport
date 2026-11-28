package com.playersupport.auth;

public record Account(int id, String username, String role) {
    public static final String PLAYER = "Player";
    public static final String SPECIALIST = "Specialist";

    public boolean specialist() {
        return SPECIALIST.equals(role);
    }
}
