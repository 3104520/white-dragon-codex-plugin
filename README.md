# 白龙额度 · Codex 插件

白龙额度是 Windows 版 Codex 的静音挂件。它随 Codex 桌面窗口出现，显示账号额度、上下文占用和会话用量。4.0 增加了浅色和深色界面、九种表情和只读插件列表。

<img src="docs/mascot.png" alt="白龙挂件和额度气泡，数值为演示数据" width="382">

## 安装

需要 Windows 11 x64，以及从 Microsoft Store 安装并已登录的 Codex 桌面版。安装在当前 Windows 用户下，使用系统自带的 .NET Framework。

1. 下载最新的 `white-dragon-codex-plugin-*-windows-x64.zip`，解压整个 ZIP。 [GitHub Releases](https://github.com/3104520/white-dragon-codex-plugin/releases/latest)
2. 在解压目录中双击 `Install.cmd`。
3. 打开 Codex 桌面版。挂件默认出现在窗口右下角。若插件列表还未更新，重启一次 Codex。

安装包使用 Codex CLI 注册本地插件 `white-dragon@white-dragon-local`。Windows 启动组件 `WhiteDragonStartup.exe` 随当前用户登录运行，在 Codex 窗口出现时加载挂件，窗口结束时卸载挂件。它在后台运行，任务栏和托盘没有额外入口。在已配置白龙加载功能的 Dragon Codex Boot 安装上，会使用现有的启动监视器。

## 使用

- **拖动白龙**可以在 Codex 窗口内自由摆放，松手后保存位置。手动选择角落时会使用该角落的位置。
- **左键单击**显示短周期和每周额度，再点切换对白，第三次收起。快速连点两次会眨眼，三次会庆祝。对话完成时自动弹出额度气泡，默认 10 秒后收起。空间不足时气泡会移到白龙侧边或切换到紧凑布局。
- **右键单击**打开面板，**中键单击**直达设置。指针放在白龙上，按住 Ctrl 滚动滚轮可调整大小。面板内 Ctrl + 1 到 5 切页，F5 刷新，Esc 收起。
- **概览**展示剩余额度、重置倒计时和本地时间。右上角可刷新或复制额度摘要。若接口返回可用重置次数、个人限额或使用限制，面板会显示这些信息。挂件不会消费重置次数。
- **会话**可固定要观察的会话，查看上下文长度、缓存命中率、常用工具和最近八轮 Token 用量。默认取最近有记录的会话，不保证是屏幕上的聊天。
- **插件**按来源列出 Codex CLI 返回的本机插件、版本和启用状态，可搜索及只看已启用项。默认读取本机列表，结果缓存一分钟。点「查询云端插件」可通过 Codex 读取远程目录，超时仍保留已有列表。会话工具次数来自明确记录的工具名，不能据此推断每个插件实际被调用的次数。其他插件不会被更改。
- **表情**可预览轻绘版九种表情，或切回原版四张图。开工、思考、完成、低额度和空闲时都有对应动作。每个表情都支持单独换图和还原。已有自定义主图会覆盖未指定的表情，选中「待机」再点「还原」可恢复内置图。
- **设置**提供跟随系统、云白、月夜三种配色。可关闭动作和流光，调整气泡预览、不透明度、显示时间、统计栏和对白。开启提醒时，任一主额度窗口剩余 ≤ 10% 会弹出提示，同一运行期间同一重置周期只提醒一次。可以暂停自动提醒 30 分钟。

额度气泡和详情面板可见时，边框会在浅金、淡紫和雾蓝之间流动，标题和额度数字也有流光。小尺寸气泡使用独立的紧凑排版。挂件优先使用系统已有的 Anthropic Sans、Serif 和 Mono。中文采用随插件加载的资源圆体 CN，透明窗口使用灰度抗锯齿。流光跟随 Windows 的动画效果设置。 [资源圆体](https://github.com/CyanoHao/Resource-Han-Rounded) · [字体许可](https://github.com/CyanoHao/Resource-Han-Rounded/blob/v0.990/LICENSE.txt)

<img src="docs/preview.png" alt="统计面板和挂件设置预览，数值为演示数据" width="600">

Codex 在前台时，挂件监听本地会话日志的写入，合并密集事件后增量解析，并每 5 秒补查一次文件。另有独立的 `account/rateLimits/read` 查询，默认每 15 秒执行一次，可选 10、15 或 60 秒。打开气泡、打开面板、对话完成或重置时会提前查询。服务端数据或会话日志本身可能有延迟。接口暂时失败会延长自动重试间隔，面板仍可手动刷新。

挂件从 Codex 本地会话日志汇总统计，位置和自定义素材保存在 `~/.codex/plugins/data/white-dragon@white-dragon-local/`。设置了 `CODEX_HOME` 的用户使用该目录下相同的相对路径。

## 更新与卸载

更新时解压新版 ZIP 并再次运行 `Install.cmd`。插件同时包含根目录 `plugin.json` 和兼容清单 `.codex-plugin/plugin.json`。平时可在 Codex 的插件列表开关白龙额度。回退到 3.x 前先用下方命令卸载 4.x，避免新版清单残留，再解压旧版并安装。请先备份插件数据目录。

使用发行包安装的用户可以在 PowerShell 中运行以下命令，卸载插件并清理本版本注册的 Windows 启动项。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Programs\WhiteDragonCodexPlugin\install.ps1" -Uninstall
```

### 已有本地安装

如果过去从其他目录注册过 `white-dragon-local`，安装脚本会提示现有路径。需要迁移到发行包时，先注销旧的来源，再运行 `Install.cmd`。

```powershell
codex plugin marketplace remove white-dragon-local
```

## 从源码构建

在 Windows x64 上，用 Windows PowerShell 从仓库目录运行以下命令。编译器使用 Windows 自带的 64 位 .NET Framework C# 编译器。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\pack.ps1
```

`build.ps1` 生成插件 DLL 和启动组件。`pack.ps1` 在 `dist/` 生成可安装的 ZIP 及 SHA-256 校验文件。可使用 `install.ps1 -ValidateOnly` 核对解压后的发行包和本机 Codex 版本。

运行 `tests/run-quota-tests.ps1` 可以复查额度顺序、离线重试、插件列表和日志写入通知。运行 `tests/run-widget-tests.ps1` 可测试界面交互、设置迁移、表情、警告及多种 DPI 布局。两个脚本均使用测试数据。界面预览保存在 `dist` 下的独立测试目录。

启动组件复用了 Dragon Codex Boot 的插件加载代码，该部分的 MIT 许可随源码和发行包附带。 [MIT 许可](licenses/DragonCodexBoot-MIT.txt)
