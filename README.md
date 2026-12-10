# SMB 挂载助手 (SmbMounter)

解决 Windows 资源管理器因 SMB 网络驱动器卡死的问题。

---

## 问题背景

Windows 映射网络驱动器（SMB）时，如果远程服务器不可达或网络延迟高，Windows 资源管理器会频繁卡死（转圈/无响应）。这是因为 Explorer 会同步尝试重连所有映射驱动器，阻塞 UI 线程。

## 解决方案

本工具**替代 Windows 原生的映射网络驱动器功能**：

- 独立的系统托盘应用，不依赖 Explorer
- 通过 Windows 网络连接 API 在后台挂载/卸载 SMB 驱动器
- 启动时等待网络就绪后再挂载，带重试机制
- 关闭窗口不退出，最小化到系统托盘
- 退出时仅尝试卸载本次运行建立的映射；有文件在使用时不强制断开

### 为什么不会卡 Explorer？

1. 本工具新建的映射不保存为 Windows 持久连接，不修改全局设置。
2. 挂载操作在后台执行；已被其他共享占用的盘符不会被替换。
3. Windows 对已连接但后来失联的共享仍可能等待网络响应。

---

## 安装方法

### 方法一：安装包（推荐）

1. 下载 `SmbMounter_Setup_x.x.x.exe`
2. 双击运行，需要管理员权限
3. 默认安装路径：`C:\Program Files\SMB Mounter`
4. 可选勾选"开机自动启动"和"创建桌面图标"
5. 安装完成后可启动；安装包内置运行时，无需另装 .NET

**升级**：旧版本可直接运行新版安装包，原位升级并保留配置。

从 v1.1.4 起，客户端通过 GitHub 网页的 Latest 跳转和 Release 附件 `SmbMounter-update.json` 检查更新，不再调用需要配额的 GitHub REST API。发布新版时必须把安装包和清单一起上传，再标为 Latest。用 `powershell -NoProfile -File scripts\update-manifest.ps1 -Installer publish\SmbMounter_Setup_<版本>.exe` 根据实际安装包生成清单。

从 v1.1.2 开始，安装版启动后会自动检查 GitHub 正式版，也可在托盘右键选择 **检查更新**。v1.1.3 起，主窗口顶部也有 **检查更新** 按钮。发现新版会先询问，确认后下载完整安装包，显示进度并校验大小和 SHA-256。下载完成可立即退出、安装并重新打开；选稍后，则在本次运行从托盘主动退出时安装，不自动重开。关闭窗口到托盘不触发安装。绿色版仍手动更新。

**卸载**：开始菜单 → 卸载 SMB Mounter，或 控制面板 → 卸载程序

### 方法二：绿色版

1. 下载 `SmbMounter.exe` 和 `app.ico`（放在同一目录）
2. 双击 `SmbMounter.exe` 即可运行
3. 配置文件在 `%APPDATA%\SmbMounter\config.json`

---

## 使用步骤

### 第一步：清理已有的 Windows 网络映射

如果你之前用 Windows 自带的"映射网络驱动器"挂过 SMB，先全部断开，避免冲突：

1. 打开 **CMD**（命令提示符）
2. 查看当前映射：
   ```
   net use
   ```
3. 逐个删除（把 `Z:` 换成你的盘符）：
   ```
   net use Z: /delete /y
   ```
4. 确认清空：
   ```
   net use
   ```
   应该显示"列表是空的"

### 第二步：启动 SmbMounter

- 安装版：开始菜单 → SMB Mounter
- 绿色版：双击 `SmbMounter.exe`
- 程序启动后出现在**系统托盘**（右下角时钟旁边）
- 双击托盘图标可打开主界面

### 第三步：添加 SMB 驱动器

1. 点击主界面 **➕ 添加** 按钮
2. 填写信息：

   | 字段 | 说明 | 示例 |
   |------|------|------|
   | 盘符 | 未使用的英文字母 (D-Z) | `Z` |
   | SMB 路径 | 共享路径 | `\\192.168.1.100\share` |
   | 用户名 | 可选，留空用当前 Windows 账号 | `admin` |
   | 密码 | 可选 | `123456` |
   | 备注 | 可选，方便识别（挂载日志中会显示） | `NAS共享` |

3. 不知道共享名时，先填服务器名称或 IP，再点 **浏览共享**。选择一个共享文件夹后会自动填入完整路径。浏览使用当前 Windows SMB 会话，不会挂载或断开盘符；如服务器不允许列出共享，可先在资源管理器登录，或手动填写已知路径。
4. 点击 **确定** 只保存，或点 **保存并挂载** 立即挂载选中的共享。

重复以上步骤添加更多驱动器。

### 第四步：挂载

- 点击 **🔗 全部挂载** — 一键挂载所有已启用的驱动器
- 或者右键单个驱动器 → **🔗 挂载此项**（即使该项未勾选，也可手动挂载）
- 底部日志区会实时显示挂载进度

挂载成功后，在"此电脑"里就能看到对应的网络驱动器盘符。

### 第五步：设置开机自启（推荐）

1. 点击 **⚙️ 设置** 按钮
2. 勾选以下选项：
   - ✅ **开机自动启动** — 注册表方式，开机后自动运行
   - ✅ **启动后自动挂载所有驱动器** — 免去手动点挂载
   - ✅ **最小化到系统托盘启动** — 开机不弹窗口
3. 点击 **保存**

设置完成后，以后每次开机就会自动挂载，不需要任何操作。

### 日常使用

| 操作 | 方法 |
|------|------|
| 挂载全部 | 主界面点击 **🔗 全部挂载**，或托盘右键 → 全部挂载 |
| 卸载全部 | 主界面点击 **🔓 全部卸载**，或托盘右键 → 全部卸载 |
| 挂载单个 | 右键列表中某一行 → 挂载此项 |
| 卸载单个 | 右键列表中某一行 → 卸载此项 |
| 编辑 | 双击列表中的行，或右键 → 编辑 |
| 删除 | 选中某行按 Delete 键，或右键 → 删除 |
| 暂时禁用 | 右键 → 切换启用/禁用（不会删除配置） |
| 刷新状态 | 点击 **🔄 刷新状态** 查看当前挂载情况 |
| 打开主界面 | 双击托盘图标 |
| 完全退出 | 托盘右键 → **❌ 退出**（只尝试卸载本次运行建立的映射） |

---

## 编译方法

### 前置要求

- Windows 10 / 11
- .NET 8 SDK：`winget install Microsoft.DotNet.SDK.8`
- Inno Setup 6（仅打包安装包需要）：https://jrsoftware.org/isdl.php

### 一键编译（仅 EXE）

```
双击 build.bat
```

### 一键编译 + 打包安装包

```
双击 package.bat
```

生成文件：
- `publish\SmbMounter.exe` — 绿色版 EXE
- `publish\SmbMounter_Setup_x.x.x.exe` — 安装包

### 手动编译

```bash
# 仅编译
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true

# 编译 + 打包安装包（需要 Inno Setup）
"C:\Program Files (x86)\Inno Setup 6\ISCC.exe" setup.iss
```

---

## 配置文件

配置存储在 `%APPDATA%\SmbMounter\config.json`

示例：
```json
{
  "Drives": [
    {
      "Enabled": true,
      "DriveLetter": "Z",
      "RemotePath": "\\\\192.168.1.100\\share",
      "Username": null,
      "Password": null,
      "Remark": "NAS共享"
    }
  ],
  "AutoStart": true,
  "MountDelaySeconds": 10,
  "RetryCount": 3,
  "RetryIntervalSeconds": 5,
  "AutoMountOnStart": true,
  "StartMinimized": true,
  "ShowNotificationOnMount": true
}
```

---

## 设置项说明

| 设置 | 默认值 | 说明 |
|------|--------|------|
| 开机自动启动 | 关 | 写入注册表，开机自启 |
| 启动后自动挂载 | 开 | 程序启动后自动挂载所有已启用的驱动器 |
| 最小化到托盘启动 | 关 | 开机后不显示窗口，安静运行 |
| 挂载成功后显示通知 | 开 | 托盘气泡提示 |
| 启动延迟 | 10 秒 | 等网络就绪后再挂载，避免开机时网络还没连上 |
| 重试次数 | 3 次 | 挂载失败后重试几次 |
| 重试间隔 | 5 秒 | 两次重试之间的等待时间 |

---

## 技术栈

- C# .NET 8 WinForms
- 系统托盘 NotifyIcon
- Windows WNet API 挂载
- JSON 配置持久化（System.Text.Json）
- Inno Setup 6 安装包