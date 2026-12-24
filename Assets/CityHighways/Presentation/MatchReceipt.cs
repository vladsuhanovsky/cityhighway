using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    internal static class MatchReceipt
    {
        internal static string Summary(Profiles.Credit c, bool en)
        {
            var parts = new List<string> { (en ? "Remaining influence +" : "Остаток влияния +") + c.Amount };
            if (c.AchievementReward > 0) parts.Add((en ? "Achievements +" : "Достижения +") + c.AchievementReward);
            if (c.DailyReward > 0) parts.Add((en ? "Daily challenge +" : "Задание дня +") + c.DailyReward);
            if (c.MasteryReward > 0) parts.Add((en ? "Mastery +" : "Мастерство +") + c.MasteryReward);
            if (c.Compensation > 0) parts.Add((en ? "Duplicate frame +" : "Компенсация за рамку +") + c.Compensation);
            return string.Join("  ·  ", parts);
        }

        internal static void AddTo(VisualElement parent, Profiles.Credit c, bool en)
        {
            var header = Ui.Text($"{c.Profile}   +{c.Total}   ·   " +
                (en ? "Wallet " : "Кошелёк ") + $"{c.WalletBefore} → {c.WalletAfter}", 15f, Theme.Gold, true);
            header.style.whiteSpace = WhiteSpace.Normal;
            header.style.marginTop = 8f;
            parent.Add(header);
            var summary = Ui.Text(Summary(c, en), 13f, Theme.Text);
            summary.style.whiteSpace = WhiteSpace.Normal;
            parent.Add(summary);

            var details = new List<string>();
            if (!string.IsNullOrEmpty(c.DistrictUpgrade))
                details.Add(string.Format(LocalizationService.Get("mastery.district.upgrade"), c.DistrictUpgrade));
            if (c.Unlocked != null)
                foreach (var award in c.Unlocked) details.Add($"{award.Title} +{award.Reward}");
            if (c.Mastery != null)
                foreach (var node in c.Mastery)
                {
                    bool duplicate = node.Item == CharacterMastery.MasterFrame && c.Compensation > 0;
                    string reward = duplicate ? "+" + c.Compensation : CharacterMastery.RewardText(node);
                    details.Add(node.Title + " · " + reward);
                }
            if (details.Count == 0) return;
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.maxHeight = 68f;
            scroll.style.flexShrink = 0;
            var line = Ui.Text(string.Join("   ·   ", details), 13f, Theme.Gold);
            line.style.whiteSpace = WhiteSpace.Normal;
            scroll.Add(line);
            parent.Add(scroll);
        }
    }
}
