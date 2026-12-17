// Single source of truth for candidate bar skin display names, swatches, and YAML metadata.
// Preserves internal state.json and YAML scheme IDs for backward-compatible upgrades.
using System;
using System.Drawing;

namespace RimeWeaselSuite
{
    public sealed class SkinDescriptor
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string YamlLightName { get; set; }
        public string YamlDarkName { get; set; }
        public string Subtitle { get; set; }
        public bool DefaultNoDot { get; set; }
        public Color DotColor { get; set; }
        public Color DotBorderColor { get; set; }
    }

    public static class SkinCatalog
    {
        private static readonly SkinDescriptor[] AllSkins = new SkinDescriptor[]
        {
            new SkinDescriptor
            {
                Id = "apple_sequoia",
                DisplayName = "晴空磨砂",
                YamlLightName = "晴空磨砂 浅色",
                YamlDarkName = "晴空磨砂 深色",
                Subtitle = "无点 · 磨砂 · 半亮悬停",
                DefaultNoDot = true,
                DotColor = Color.FromArgb(0, 122, 255),
                DotBorderColor = Color.FromArgb(0, 96, 204)
            },
            new SkinDescriptor
            {
                Id = "apple_glass",
                DisplayName = "通透浅玻",
                YamlLightName = "通透浅玻 浅色",
                YamlDarkName = "通透浅玻 深色",
                Subtitle = "无点 · 疏朗 · 半透胶囊",
                DefaultNoDot = true,
                DotColor = Color.FromArgb(92, 174, 255),
                DotBorderColor = Color.FromArgb(132, 184, 232)
            },
            new SkinDescriptor
            {
                Id = "apple_graphite",
                DisplayName = "深墨黑",
                YamlLightName = "深墨黑 浅色",
                YamlDarkName = "深墨黑 深色",
                Subtitle = "无点 · 深墨 · 全亮胶囊",
                DefaultNoDot = true,
                DotColor = Color.FromArgb(40, 42, 48),
                DotBorderColor = Color.FromArgb(115, 120, 130)
            },
            new SkinDescriptor
            {
                Id = "warm_stone",
                DisplayName = "暖石松绿",
                YamlLightName = "暖石松绿 浅色",
                YamlDarkName = "暖石松绿 深色",
                Subtitle = "圆点 · 配置中心同款",
                DefaultNoDot = false,
                DotColor = Color.FromArgb(15, 122, 82),
                DotBorderColor = Color.FromArgb(10, 92, 60)
            },
            new SkinDescriptor
            {
                Id = "peach_blossom",
                DisplayName = "蜜桃奶芙",
                YamlLightName = "蜜桃奶芙 浅色",
                YamlDarkName = "蜜桃奶芙 深色",
                Subtitle = "无点 · 奶油珊瑚桃",
                DefaultNoDot = true,
                DotColor = Color.FromArgb(236, 114, 102),
                DotBorderColor = Color.FromArgb(204, 86, 76)
            },
            new SkinDescriptor
            {
                Id = "lilac_mist",
                DisplayName = "紫霞鸢尾",
                YamlLightName = "紫霞鸢尾 浅色",
                YamlDarkName = "紫霞鸢尾 深色",
                Subtitle = "无点 · 灵动鸢尾紫",
                DefaultNoDot = true,
                DotColor = Color.FromArgb(134, 100, 240),
                DotBorderColor = Color.FromArgb(102, 74, 198)
            },
            new SkinDescriptor
            {
                Id = "wechat",
                DisplayName = "翠影清绿",
                YamlLightName = "翠影清绿 浅色",
                YamlDarkName = "翠影清绿 深色",
                Subtitle = "圆点 · 清爽高对比",
                DefaultNoDot = false,
                DotColor = Color.FromArgb(7, 193, 96),
                DotBorderColor = Color.FromArgb(5, 152, 74)
            }
        };

        public static SkinDescriptor[] GetAll()
        {
            return AllSkins;
        }

        public static SkinDescriptor Find(string presetId)
        {
            string norm = InstalledState.SanitizeThemePreset(presetId);
            for (int i = 0; i < AllSkins.Length; i++)
            {
                if (string.Equals(AllSkins[i].Id, norm, StringComparison.OrdinalIgnoreCase))
                {
                    return AllSkins[i];
                }
            }
            return AllSkins[AllSkins.Length - 1];
        }

        public static string GetDisplayName(string presetId)
        {
            return Find(presetId).DisplayName;
        }
    }
}
