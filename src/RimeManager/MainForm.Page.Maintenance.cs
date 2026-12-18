// Maintenance page: service recovery, official Weasel settings, about/licenses, and clean uninstall.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RimeWeaselSuite
{
    internal sealed partial class MainForm : Form
    {
        private void BuildDiagPage(Panel page)
        {
            AddPageHeader(page, "维护与卸载", "重启输入法后台服务、修复系统组件注册或执行零残留彻底卸载");

            _cardDiagOps = new ModernCard
            {
                HeaderTitle = "后台服务维护与环境修复",
                Location = new Point(20, 72),
                Size = new Size(666, 200)
            };

            _btnAboutLicense = new ModernButton
            {
                Text = "关于与开源许可",
                Variant = ModernButtonVariant.Ghost,
                Location = new Point(526, 5),
                Size = new Size(124, 25),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _btnAboutLicense.Click += delegate { ShowAboutLicenseDialog(); };

            _btnRestart = new ModernButton
            {
                Text = "重启小狼毫服务",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(16, 46),
                Size = new Size(204, 34)
            };
            _btnRestart.Click += delegate { ExecuteRestartWeaselAsync(); };

            _btnFixAcl = new ModernButton
            {
                Text = "修复输入法注册与权限",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(230, 46),
                Size = new Size(204, 34)
            };
            _btnFixAcl.Click += delegate { ExecuteFixAclAsync(); };

            _btnOpenLogs = new ModernButton
            {
                Text = "打开运行日志目录",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(444, 46),
                Size = new Size(206, 34)
            };
            _btnOpenLogs.Click += delegate
            {
                try
                {
                    string logDir = Path.Combine(_state.ManagerDir, "logs");
                    if (!Directory.Exists(logDir)) Directory.CreateDirectory(logDir);
                    OpenFolderSafe(logDir);
                }
                catch (Exception ex)
                {
                    ShowMsg("无法打开日志目录：" + ex.Message, ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            _btnOpenUser = new ModernButton
            {
                Text = "打开词库文件夹",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(16, 90),
                Size = new Size(204, 34)
            };
            _btnOpenUser.Click += delegate { OpenFolderSafe(_state.UserDataDir); };

            _btnOfficialSettings = new ModernButton
            {
                Text = "输入法官方设定",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(230, 90),
                Size = new Size(204, 34)
            };
            _btnOfficialSettings.Click += delegate { LaunchWeaselDeployerOfficial(); };

            _btnImportBackup = new ModernButton
            {
                Text = "导入配置备份...",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(444, 90),
                Size = new Size(206, 34)
            };
            _btnImportBackup.Click += delegate { OnImportBackupConfigClick(); };

            _diagDiv = new Panel { Location = new Point(16, 134), Size = new Size(634, 1), Tag = "hairline", BackColor = _palette.Hairline };

            _lblDiagRootNote = new Label
            {
                Text = "",
                Tag = "muted",
                Location = new Point(16, 146),
                Size = new Size(470, 42),
                AutoEllipsis = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent
            };

            _btnMigrateUserData = new ModernButton
            {
                Text = "迁移词库目录...",
                Variant = ModernButtonVariant.Secondary,
                Location = new Point(500, 148),
                Size = new Size(150, 32)
            };
            _btnMigrateUserData.Click += OnMigrateUserDataClick;

            RefreshDiagRootNoteText();

            _cardDiagOps.Controls.AddRange(new Control[]
            {
                _btnAboutLicense,
                _btnRestart, _btnFixAcl, _btnOpenLogs,
                _btnOpenUser, _btnOfficialSettings, _btnImportBackup,
                _diagDiv,
                _lblDiagRootNote,
                _btnMigrateUserData
            });

            _cardDiagUninstall = new ModernCard
            {
                HeaderTitle = "彻底卸载（零残留）",
                IsDangerCard = true,
                Location = new Point(20, 240),
                Size = new Size(666, 174)
            };

            var lblUninstDesc = new Label
            {
                Text = "将彻底移除本机上的" + ProductIdentity.SuiteNameZh + "、小狼毫引擎、计划任务、开始菜单快捷方式与本地目录。\r\n" +
                       "可在卸载前选择将个人自造词与偏好配置备份至桌面；外部云盘与 WebDAV 远端备份绝不会被删除。",
                Location = new Point(16, 46),
                Size = new Size(634, 58),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent
            };

            _btnUninstall = new ModernButton
            {
                Text = "卸载并清理全部本机数据...",
                Variant = ModernButtonVariant.Danger,
                Location = new Point(16, 118),
                Size = new Size(240, 36)
            };
            _btnUninstall.Click += delegate
            {
                if (Thread.VolatileRead(ref _busyFlag) != 0)
                {
                    ShowMsg("请等待当前后台任务完成后再执行卸载。", ProductIdentity.ManagerTitleZh, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                using (var dlg = new CleanUninstallDialog(_state, _palette))
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        string arg = dlg.BackupToDesktop ? "--apply-uninstall-backup" : "--apply-uninstall-clean";
                        if (ManagerProgram.RelaunchElevatedNoWait(arg))
                        {
                            Close();
                        }
                    }
                }
            };

            _cardDiagUninstall.Controls.AddRange(new Control[] { lblUninstDesc, _btnUninstall });
            page.Controls.AddRange(new Control[] { _cardDiagOps, _cardDiagUninstall });
        }

        private void RefreshDiagRootNoteText()
        {
            if (_lblDiagRootNote == null || _state == null) return;
            bool isSplit = SystemIntegration.IsCustomSplitUserData(_state.RootDir, _state.UserDataDir);
            _lblDiagRootNote.Text = isSplit
                ? ("程序目录：" + _state.RootDir + "（Weasel / Manager）\r\n独立词库目录：" + _state.UserDataDir)
                : ("当前安装目录：" + _state.RootDir + "\r\n（程序与词库统一收拢于此；可点右侧按钮单独迁移 UserData 到其他分区）");
        }

        private void ShowAboutLicenseDialog()
        {
            SuiteReleaseInfo requestedUpgrade = null;
            using (var dlg = new AboutLicenseDialog(_state, _palette, _pendingSuiteRelease))
            {
                dlg.ShowDialog(this);
                requestedUpgrade = dlg.RequestedSuiteUpgrade;
            }
            if (requestedUpgrade != null)
            {
                StartSuiteUpgradeFlow(requestedUpgrade);
            }
        }
    }
}
