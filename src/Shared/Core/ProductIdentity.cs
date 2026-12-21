// SongYun Input Suite product metadata, URLs, registry keys, and version constants.
// Single source of truth shared across RimeManager, SetupStub, and core services.
using System;
using System.Reflection;

namespace RimeWeaselSuite
{
    public static class ProductIdentity
    {
        public const string SuiteNameZh = "松韵输入套件";
        public const string SuiteShortZh = "松韵";
        public const string SuiteNameEn = "SongYun";
        public const string SuiteProductDisplayName = "松韵输入套件 (SongYun)";

        public const string ManagerTitleZh = "松韵配置中心";
        public const string ManagerWindowTitleZh = "松韵配置中心（雾凇拼音 + 万象语法模型）";
        public const string SetupTitleZh = "松韵输入套件安装向导（雾凇拼音 + 万象模型）";
        public const string SetupHeroZh = "松韵输入套件一键安装";
        public const string CompanionNameZh = "松韵快捷助手";
        public const string BrandSubtitleZh = "雾凇拼音 · 万象模型";

        public const string Publisher = "smileyxy";
        public const string RepoOwner = "smileyxy";
        public const string RepoName = "songyun-ime";
        public const string RepoUrl = "https://github.com/smileyxy/songyun-ime";
        public const string ReleasesPageUrl = "https://github.com/smileyxy/songyun-ime/releases";
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/smileyxy/songyun-ime/releases/latest";
        public const string LicenseName = "GPL-3.0";

        public const string UninstallRegPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\SongYunInputSuite";
        public const string LegacyUninstallRegPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\RimeWeaselOneClick";

        public const string StartMenuFolderZh = "松韵输入套件";
        public const string StartMenuManagerLnkZh = "松韵配置中心.lnk";
        public const string StartMenuUninstallLnkZh = "卸载松韵输入套件.lnk";
        public const string LegacyManagerLnkZh = "小狼毫配置中心.lnk";

        private static string _cachedVersion;

        public static string SuiteVersion
        {
            get
            {
                if (!string.IsNullOrEmpty(_cachedVersion)) return _cachedVersion;
                string v = "1.4.4";
                try
                {
                    Assembly asm = typeof(ProductIdentity).Assembly;
                    object[] attrs = asm.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);
                    if (attrs != null && attrs.Length > 0)
                    {
                        var infoAttr = attrs[0] as AssemblyInformationalVersionAttribute;
                        if (infoAttr != null && !string.IsNullOrWhiteSpace(infoAttr.InformationalVersion))
                        {
                            v = infoAttr.InformationalVersion.Trim();
                        }
                    }
                }
                catch { }
                _cachedVersion = v;
                return v;
            }
        }

        public static string UserAgent
        {
            get
            {
                return "SongYun-IME/" + SuiteVersion + " (+" + RepoUrl + ")";
            }
        }
    }
}
