# 拾盘 Shipan

一款 Windows 本地磁盘分析和文件整理工具。用 C#、WinForms 和 WebView2 实现，界面资源随程序打包。无需管理员权限。

**[下载 Windows x64 便携版（ZIP）](https://github.com/Aobaxi/shipan/releases/download/v1.0.0/shipan-win-x64.zip)** · [校验值与版本说明](https://github.com/Aobaxi/shipan/releases/tag/v1.0.0)

适用于 Windows 10 或 11 x64，需要 .NET Framework 4.8 和 Edge WebView2 Runtime。完整解压，保留三个 DLL 与 Shipan.exe 在同一目录，双击 Shipan.exe。此版本未签名。建议先用测试文件检查暂存和还原，永久删除会绕过回收站。

**先用少量副本试跑。** 普通清理会将文件移到同一卷的暂存区，暂时不会释放空间。在「暂存与撤销」中按住按钮 2 秒会永久删除所选暂存文件，绕过回收站，无法撤销。

## 使用

打开 `Shipan.exe` 后，首页读取固定磁盘容量，检查下载目录和常见缓存。整盘分析需要手动选择。勾选文件后先预览，再确认执行。全选覆盖筛选结果的所有页，切换筛选会保留以前的选择，按 Esc 可清空选择或退出预览。

- **空间分析**按目录查看占用，默认列出至少 100 MB 的常见个人文件。跨盘搬移会逐个复制并校验 SHA-256，通过后移除源文件。
- **重复文件**递归扫描指定目录，只在同一文件夹内比较大小和 SHA-256。每组保留修改时间最早的一份。
- **缓存清理**检查临时文件、错误报告、浏览器和应用缓存。默认保留最近 7 天，开发缓存至少保留 14 天。
- **文件归类**只处理所选文件夹的第一层。按类型新建目录，重名时添加序号。请避开依赖相对路径的工程文件。

## 构建

需要 Windows 10 或 11 x64、.NET Framework 4.8、系统自带的 `tar.exe`、Edge WebView2 Runtime 和 64 位 Node.js 20 或更新版本。建议把仓库放在普通的本地 NTFS 目录，例如 `C:\dev\shipan`。

在项目根目录运行下列命令。Chromium 无头浏览器用于生成多尺寸程序图标和运行界面测试。

```powershell
npm ci
npx playwright-core install chromium --only-shell
curl.exe -fL https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.2365.46/microsoft.web.webview2.1.0.2365.46.nupkg -o webview2.nupkg
npm run build
```

构建脚本核对 SDK 的 SHA-512，提取两个 .NET 程序集及 x64 加载器。输出到新建的 `dist/shipan-*` 子目录，完整路径见构建日志。运行时需将 `Shipan.exe` 和三个 DLL 放在一起。图标许可见 [Lucide-LICENSE.txt](Lucide-LICENSE.txt)。

## 测试

完成依赖准备后运行 `npm test`。脚本会重新构建，在 `dist/ShipanCheck_*` 中创建临时样本并验证查重、归类、暂存、撤销、永久删除、文件占用、硬链接和取消扫描。界面测试使用模拟数据和无头浏览器。测试不启动桌面程序，也不覆盖实际跨卷搬移。测试目录位于受保护路径或同步盘时，文件操作会被拒绝。

## 操作范围与恢复

文件操作仅支持本机 NTFS 固定卷。程序会跳过链接、离线占位文件和已识别的云盘路径。自定义同步目录和软件安装目录可能无法识别，请勿选择这些位置。容量按文件逻辑大小统计，单次最多返回 5 万个候选和 1,000 个占用目录。

在「暂存与撤销」中可还原暂存文件、撤销归类和跨盘搬移。原位置被占用、原目录不存在、文件被锁定或校验失败时，操作可能跳过。跨盘搬移中断时请检查源文件和目标副本。

操作记录包含文件路径，保存在 `%LOCALAPPDATA%\Shipan\Records`。同卷暂存区为相邻的 `Vault`，其他卷使用根目录下的隐藏文件夹 `.Shipan-<用户 SID>`。移除程序或清理这些目录前，请先处理暂存内容。重要文件需另行备份。
