namespace Game.Lucky
{
    /// <summary>The words of Lucky Hands in English and Turkish; every string is a literal, so choosing one allocates nothing.</summary>
    public static class LuckyText
    {
        private static readonly string[] KindEn =
            { "HIGH CARD", "PAIR", "TWO PAIR", "THREE OF A KIND", "STRAIGHT", "FLUSH", "FULL HOUSE", "FOUR OF A KIND", "STRAIGHT FLUSH" };
        private static readonly string[] KindTr =
            { "YÜKSEK KART", "ÇİFT", "İKİ ÇİFT", "ÜÇLÜ", "SIRA", "RENK", "FULL", "DÖRTLÜ", "RENK SIRASI" };
        private static readonly string[] JokerEn =
            { "PLAIN JOKER", "CHIP STACK", "PAIR LOVER", "HEARTBEAT", "FACE CARD", "DOUBLE DOWN", "FINAL HAND", "THRIFTY", "ODD LOT", "EVEN STEVEN" };
        private static readonly string[] JokerTr =
            { "SADE JOKER", "FİŞ YIĞINI", "ÇİFT AŞIĞI", "KALP ATIŞI", "RESİMLİ KART", "İKİYE KATLA", "SON EL", "TASARRUFLU", "TEK SAYILAR", "ÇİFT SAYILAR" };
        private static readonly string[] HintEn =
        {
            "+4 MULT", "+30 CHIPS", "+8 MULT FOR PAIRS", "+3 MULT PER HEART", "+20 CHIPS PER FACE", "x2 MULT STRAIGHT/FLUSH",
            "x2 MULT LAST HAND", "+1 MULT PER $5", "+31 CHIPS A 3 5 7 9", "+4 MULT 2 4 6 8 10",
        };
        private static readonly string[] HintTr =
        {
            "+4 ÇARPAN", "+30 FİŞ", "ÇİFTTE +8 ÇARPAN", "KALP BAŞINA +3", "RESİM BAŞINA +20 FİŞ", "SIRA/RENKTE x2",
            "SON ELDE x2", "5$ BAŞINA +1", "+31 FİŞ A 3 5 7 9", "+4 ÇARPAN 2 4 6 8 10",
        };
        private static readonly string[] BlindEn = { "SMALL BLIND", "BIG BLIND", "BOSS BLIND" };
        private static readonly string[] BlindTr = { "KÜÇÜK KÖR", "BÜYÜK KÖR", "PATRON" };
        private static readonly string[] DebuffEn = { "BOSS: SPADES SCORE NOTHING", "BOSS: HEARTS SCORE NOTHING", "BOSS: DIAMONDS SCORE NOTHING", "BOSS: CLUBS SCORE NOTHING" };
        private static readonly string[] DebuffTr = { "PATRON: MAÇA PUAN VERMEZ", "PATRON: KALP PUAN VERMEZ", "PATRON: KARO PUAN VERMEZ", "PATRON: SİNEK PUAN VERMEZ" };

        /// <summary>Chooses between the two languages.</summary>
        public static string T(bool turkish, string english, string turkishText) => turkish ? turkishText : english;

        /// <summary>The name of a kind of hand.</summary>
        public static string Kind(bool turkish, HandKind kind) => (turkish ? KindTr : KindEn)[(int)kind];

        /// <summary>The name of a joker.</summary>
        public static string Joker(bool turkish, JokerKind joker) => (turkish ? JokerTr : JokerEn)[(int)joker];

        /// <summary>What a joker does, in a few words.</summary>
        public static string Hint(bool turkish, JokerKind joker) => (turkish ? HintTr : HintEn)[(int)joker];

        /// <summary>The name of a blind.</summary>
        public static string Blind(bool turkish, int blind) => (turkish ? BlindTr : BlindEn)[blind];

        /// <summary>What the boss does to a suit.</summary>
        public static string Debuff(bool turkish, LuckySuit suit) => (turkish ? DebuffTr : DebuffEn)[(int)suit];
    }
}
