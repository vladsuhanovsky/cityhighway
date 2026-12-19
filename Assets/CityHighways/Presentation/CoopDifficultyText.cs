using CityHighways.Core;

namespace CityHighways.Presentation
{
    public static class CoopDifficultyText
    {
        static bool En => LocalizationService.Language == "en";
        public static string Title(int value)
        {
            switch (CooperativeDifficulty.Normalize(value))
            {
                case CoopDifficultyKind.Easy: return En ? "Easy" : "Лёгкая";
                case CoopDifficultyKind.Hard: return En ? "Hard" : "Сложная";
                default: return En ? "Normal" : "Обычная";
            }
        }

        public static string Hint(int value)
        {
            switch (CooperativeDifficulty.Normalize(value))
            {
                case CoopDifficultyKind.Easy: return En ? "Longer deadlines, slower crisis. Separate records; no weekly club credit." : "Больше времени, медленнее кризис. Отдельный зачёт без вклада в цель клуба.";
                case CoopDifficultyKind.Hard: return En ? "Shorter deadlines, faster crisis. Separate records; no weekly club credit." : "Меньше времени, быстрее кризис. Отдельный зачёт без вклада в цель клуба.";
                default: return En ? "Original co-op rules; cloud records available through Steam." : "Исходные правила; облачные рекорды через Steam.";
            }
        }
    }
}
