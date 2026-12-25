# PCL2深色模式

**PCL2深色模式**（PCL2 深色模式 / PCL2深色模式补丁）是一个为官方原版 **Plain Craft Launcher 2（PCL2）** 添加深色界面的单文件补丁工具。

> **AI 辅助声明**：本程序由 AI 辅助完成。代码实现、补丁逆向分析、文档与发布材料均在 AI 协作下生成，项目作者负责需求提出、测试验证与最终发布。

**关键词**：PCL2深色模式、PCL2 深色模式、PCL2深色模式补丁、PCL2深色主题、PCL2夜间模式、PCL2 Dark Mode、PCL2 启动器 深色模式

![工具界面](docs/installer.png)

## PCL2深色模式特性

- **单文件工具**：把 `PCL2深色模式补丁.exe` 放到 `Plain Craft Launcher 2.exe` 同目录，运行后点一下即可。
- **自动适配版本**：不写死版本号，对目标 PCL2 exe 动态适配；已验证 **2.99.1.1** 与 **2.99.2.0**。
- **失败不伤原文件**：适配在临时文件上完成并校验，失败时原程序保持不变。
- **同目录干净**：补丁工具、备份与日志全部放在 `PCL\DarkMode`（隐藏文件夹）中；PCL2.exe 所在目录只多一个补丁程序。
- **一键恢复**：安装前自动备份原 exe，可随时通过工具恢复。
- **无需联网**：安装与恢复全在本地完成。
- **非官方项目**：不替换成社区版，不包含 PCL2 本体或修改后的 PCL2 二进制。

## PCL2深色模式效果截图

> 截图中的账户名称与头像已做打码处理。

PCL 2.99.2.0：

![PCL2深色模式 PCL 2.99.2.0 效果](docs/pcl-2.99.2.0.png)

PCL 2.99.1.1（玄素黑主题）：

![PCL2深色模式 PCL 2.99.1.1 效果](docs/pcl-2.99.1.1.png)

## PCL2深色模式下载

- [PCL2-DarkMode-Patch-v1.0.zip](https://github.com/A-SetSail/PCL2-DarkMode/releases/download/v1.0/PCL2-DarkMode-Patch-v1.0.zip)（推荐；解压后把 `PCL2深色模式补丁.exe` 放到 PCL2 同目录）
- [PCL2-DarkMode-Patch.exe](https://github.com/A-SetSail/PCL2-DarkMode/releases/download/v1.0/PCL2-DarkMode-Patch.exe)（直接单文件，即 `PCL2深色模式补丁.exe`）

## PCL2深色模式使用方法

1. 下载并解压 `PCL2-DarkMode-Patch-v1.0.zip`（或自行构建 exe）。
2. 把 `PCL2深色模式补丁.exe` 复制到 `Plain Craft Launcher 2.exe` 所在文件夹。
3. 关闭正在运行的 PCL2，双击 `PCL2深色模式补丁.exe`。
4. 点击 **“安装深色模式”**，提示成功后点 **“启动 PCL”**（或直接双击 PCL2）。

### 恢复安装前的版本

打开工具，点击 **“恢复备份”**；或在关闭 PCL 后，把
`PCL\DarkMode\backup\Plain Craft Launcher 2.exe` 复制回程序目录覆盖同名 exe。

### PCL 更新后

PCL 自动更新或重新安装会覆盖被修改的 exe，深色模式会失效。再次打开本工具点“安装深色模式”即可重新适配；如果新版本结构变化太大，工具会提示适配失败并且不改动原程序。

## 补丁文件放在哪里

全部位于 PCL2 自己使用的 `PCL` 目录下，`DarkMode` 目录带隐藏属性：

```
PCL\DarkMode\
├─ backup\Plain Craft Launcher 2.exe   # 安装前的原文件备份
├─ tools\                              # 自动适配工具（安装时解压）
│  ├─ PclPatcher.exe
│  ├─ dnlib.dll
│  └─ PclDarkPatch.dll
├─ manifest.txt                        # 版本、哈希、安装时间
└─ install.log                         # 操作日志
```

PCL2.exe 同目录只会多出 `PCL2深色模式补丁.exe` 一个程序；运行后不需要额外的同目录 DLL。

## PCL2深色模式工作原理

1. **安装器**（`src/PclDarkInstaller.cs`，WinForms）检测同目录的 PCL2 exe，先把当前 exe 备份到 `PCL\DarkMode\backup`。
2. 把内置的补丁器解压到 `PCL\DarkMode\tools`，对当前 PCL2 exe 运行 `PclPatcher`，输出到临时文件。
3. **补丁器**（`src/PclPatcher.cs`，基于 dnlib）对 PCL2 进行以下修改：
   - 修改 `Application.baml` 中的灰色/叠加/错误色资源为深色方案；
   - 修改 `ModSecret.ThemeRefresh` 的 HSL 亮度、主背景渐变与顶栏渐变；
   - 修改 `MyCard` 卡片背景、`MyRadioButton` 顶栏选中胶囊文字、`MyHint` 提示条等硬编码颜色；
   - 将运行时辅助组件 `PclDarkPatch.dll` 以字节资源嵌入 PCL2 的 `PCL.Resources.resources`，并在 `Application` 的前缀数组中登记；
   - 注入启动调用，使辅助组件从 PCL2 自身资源加载，不需要在 exe 同目录放 DLL。
4. **运行时辅助组件**（`src/PclDarkPatch.cs`）处理无法静态修改的少量硬编码颜色，例如黑色内存文字、白色弹出菜单/Tooltip 背景、阴影颜色等。
5. 补丁文件通过校验后，安装器才用它替换目标 exe；随后把原 exe 与新哈希写入 `manifest.txt`。

### 支持状态

| 目标文件 | 行为 |
| --- | --- |
| 官方 2.99.1.1 原版 | 直接安装 |
| 官方 2.99.2.0 原版 | 直接安装（已验证） |
| 其他结构相近的版本 | 尝试自动适配；失败则保留原程序并提示 |
| 已安装本深色补丁 | 显示“已安装” |

> 当前补丁的 IL 模式基于 2.99.1.1 / 2.99.2.0 制作；未来版本若改动很大，可能无法自动适配。适配失败不会损坏原程序。

## 构建

环境要求：

- Windows 10/11
- .NET Framework 4.x 的 `csc.exe`（安装 .NET Framework 4.8 Developer Pack 更完整）
- PowerShell 5.1+
- 无需安装 PCL2；构建只编译工具本身

```powershell
git clone https://github.com/A-SetSail/PCL2-DarkMode.git
cd PCL2-DarkMode
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

输出：

```
dist\PCL2深色模式补丁.exe
dist\使用说明.txt
dist\PCL2深色模式补丁-v1.0.zip
```

可选参数：

```powershell
.\build.ps1 -OutputDir .\dist -ReferenceAssembliesPath 'C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
```

- `third_party\dnlib\dnlib.dll` 已随仓库提供（dnlib 4.4.0，MIT）。
- 若本机没有 .NET Framework 4.8 参考程序集，脚本会尝试从 NuGet 下载 `Microsoft.NETFramework.ReferenceAssemblies.net48`。
- 构建不会生成或修改任何 PCL2 文件；测试实际安装时才需要本地有一份 PCL2。

## 仓库结构

```
.
├─ src\
│  ├─ PclDarkInstaller.cs   # 单文件安装器（WinForms GUI / CLI）
│  ├─ PclPatcher.cs         # 基于 dnlib 的 PCL2 补丁器
│  ├─ PclDarkPatch.cs       # 运行时深色辅助组件（嵌入 PCL2）
│  └─ pcl.ico               # 工具图标
├─ docs\                    # README 截图（已打码）
├─ third_party\dnlib\       # dnlib 4.4.0 与 MIT 许可
├─ build.ps1                # 构建脚本
├─ 使用说明.txt
├─ LICENSE
└─ README.md
```

## 命令行（可选）

安装器也支持无人值守调用（用于测试或脚本）：

```powershell
.\PCL2深色模式补丁.exe --install   # 返回码 0 表示成功或已安装
.\PCL2深色模式补丁.exe --restore   # 恢复备份
.\PCL2深色模式补丁.exe --status    # 把状态写入 PCL\DarkMode\status.txt
```

返回码：`0` 成功；`2` 未找到 PCL2；`3` 自动适配失败；`4` PCL 正在运行；`5` 找不到备份；`6` 其他失败。

## 已知限制

- 仅支持 Windows / .NET Framework 4.8（PCL2 本身的要求）。
- PCL 更新/重装会覆盖被修改的 exe；需要重新运行工具。
- 不是所有 PCL2 版本都保证能自动适配；只能保证已验证版本以及结构相近的版本。
- 工具会修改 PCL2 可执行文件，请只对自己有权修改的本地副本使用，并自行评估 PCL2 的许可条款。

## AI 辅助声明

本程序由 AI 辅助完成：包括补丁代码、逆向分析、安装器实现、文档与发布材料；项目作者负责需求、测试与发布。使用者应自行评估修改 PCL2 可执行文件的风险。

## 许可与致谢

- 本项目代码采用 [MIT License](LICENSE)。
- [dnlib](https://github.com/0xd4d/dnlib) 4.4.0（MIT），见 `third_party/dnlib/LICENSE.txt`。
- PCL2（Plain Craft Launcher 2）由 龙腾猫跃 / LTCatt 及贡献者开发，本项目与官方无关，也未包含 PCL2 的任何代码或二进制文件。
