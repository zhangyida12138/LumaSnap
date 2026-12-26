# LumaSnap

Windows 10/11 轻量截图工具。单文件运行，使用系统 OCR，截图和识别都在本机完成。

[下载 Windows EXE](https://github.com/zhangyida12138/LumaSnap/releases/latest/download/LumaSnap.exe) · [版本记录](https://github.com/zhangyida12138/LumaSnap/releases)

![工具栏实测预览，使用合成图片](preview.png)

## 使用

启动后常驻系统托盘。按 **Ctrl + Shift + A** 或左键单击托盘图标，再拖动框选。右键托盘图标可更换快捷键或退出。快捷键支持 Ctrl、Shift、Alt 与字母或功能键组合，设置保存在本地用户目录。

工具栏从左至右依次为画笔、矩形、文字、马赛克、选字、颜色、撤销、贴图、保存、复制图片和取消。悬停查看名称。

- 文字工具单击定位，输入后按 Enter 确认。马赛克按住拖动涂抹。涉及敏感信息时请检查最终图片，像素化不能保证彻底遮挡。
- 点击取景框里的「文」，识别后在图上拖选，按 Ctrl+C 复制文字。Ctrl+A 全选。Esc 离开选字。工具栏紫色按钮始终复制图片。
- 图钉将图片固定在最前。拖动移动，右键可选字、保存、复制或关闭。在选字模式按 Esc 恢复移动。
- Ctrl+Z 撤销标注，Ctrl+S 保存 PNG，Enter 复制图片，Esc 取消。

## 运行条件与限制

建议使用 Windows 10 22H2 或 Windows 11，需 .NET Framework 4.8。识别依赖 Windows 用户语言和已安装的 OCR 语言组件。单词内的字符位置按宽度估算，复杂排版、混合语言和小字可能有误差。此版未签名，未提供 macOS 构建。

## 构建和测试

安装 Windows 10/11 SDK，使用 64 位 PowerShell 在仓库目录运行以下命令。

~~~powershell
./build.ps1
$p = Start-Process .\LumaSnap.exe -ArgumentList '--test' -Wait -PassThru
Get-Content test.log
if ($p.ExitCode) { throw 'Tests failed' }
~~~

测试需要交互式 Windows 桌面、可用的 Ctrl+Alt+Shift+F11 和系统 OCR。测试使用合成图，短暂显示贴图并生成 preview.png。覆盖快捷键注册、冲突与释放、反向框选、标注与撤销、文字范围选择、马赛克清除识别缓存、贴图置顶与移动、OCR。未自动操作真实剪贴板和保存对话框。发布前建议在目标屏幕缩放比例下验证多屏框选、粘贴和 PNG 保存。
