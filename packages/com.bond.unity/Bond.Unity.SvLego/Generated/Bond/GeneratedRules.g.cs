namespace Bond.Lego
{
    public static class BondGeneratedRules
    {
        public const int Count = 7;
        public static readonly string[] Names =
        {
            "reactive_thorns",
            "low_hp_shield",
            "loop_trap_first",
            "loop_trap_second",
            "readme_example",
            "low_hp_not_stunned",
            "second_wind",
        };
        public static readonly string[] Texts =
        {
            "WHEN input HitButton THEN boost_power 35 for 180 frames",
            "WHEN event LowHealth starts IF Shield = 0 THEN boost_power 80 for 45 frames",
            "WHEN event LowHealth starts THEN boost_power 80 for 30 frames",
            "WHEN event Stunned starts THEN boost_power 25",
            "WHEN input HitButton IF Health < 50% of MaxHealth THEN boost_power 80 for 60 frames",
            "WHEN input HitButton IF Shield > 5 AND Health < 20% of MaxHealth AND not in Stunned THEN boost_power 12 for 8 frames",
            "WHEN event LowHealth starts IF Health > 5% of MaxHealth THEN heal 20",
        };
        public static readonly string[] Words =
        {
            "When HitButton is pressed, then boost_power 35 for 180 frames.",
            "When the LowHealth event starts, if Shield is exactly 0, then boost_power 80 for 45 frames.",
            "When the LowHealth event starts, then boost_power 80 for 30 frames.",
            "When the Stunned event starts, then boost_power 25.",
            "When HitButton is pressed, if Health is below 50% of MaxHealth, then boost_power 80 for 60 frames.",
            "When HitButton is pressed, if Shield is above 5 and Health is below 20% of MaxHealth and it is not in Stunned, then boost_power 12 for 8 frames.",
            "When the LowHealth event starts, if Health is above 5% of MaxHealth, then heal 20.",
        };
        public static readonly ulong[] Hashes = { 0xD910E3A190E514CAUL, 0x84DF6264748E3B82UL, 0x05EDF585F77D74EBUL, 0x1CEF28C35E7E6735UL, 0x2C2C36E686B6EBD7UL, 0xB14173DD92526936UL, 0x5656CAFE5B62DD06UL };
    }
}
