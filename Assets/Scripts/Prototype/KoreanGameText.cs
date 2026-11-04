namespace JujutsuDuel.Prototype
{
    public static class KoreanGameText
    {
        public static string Name(string value)
        {
            switch (value)
            {
                case "GOJO": return "고죠";
                case "SUKUNA": return "스쿠나";
                case "PLAYER": return "플레이어";
                case "OPPONENT": return "상대";
                case "DUMMY": return "연습 상대";
                default: return value;
            }
        }
    }
}
