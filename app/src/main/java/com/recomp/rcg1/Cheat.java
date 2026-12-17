package com.recomp.rcg1;

/** The 14 entries of RCG1-TRAINER's universal_trainer.txt. Order is the bit index the managed code relies on. */
enum Cheat {
    INFINITE_HEALTH("Infinite health"), FULL_SPECIAL("Full special"), GOD_MODE("God mode"),
    ADD_XP("+500 XP", true), ADD_MONEY("+1000 money", true), SUPER_SPEED("Super speed"),
    SLOW_MOTION("Slow motion x0.5"), TURBO("Turbo x2"), SUPER_JUMP("Super jump"),
    ONE_HIT_KILLS("One-hit kills"), FREEZE_ENEMIES("Freeze enemies"),
    DEBUG_INVINCIBLE("Dev flag: debugInvincible"), INVINCIBLE("Dev flag: Invincible"),
    IGNORE_SPECIAL("Dev flag: ignore special cost");

    final String label;
    /** One-shot cheats are pressed in game rather than switched on. */
    final boolean oneShot;
    Cheat(String l) { this(l, false); }
    Cheat(String l, boolean o) { label = l; oneShot = o; }
    int bit() { return 1 << ordinal(); }
}
