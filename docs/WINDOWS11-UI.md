# Windows 主程序界面

Windows 端使用 Windows Forms 桌面控件。左侧导航提供连接与音频、使用指南、运行日志和设置，后三页在首次打开时创建。连接状态、开始接收和断开按钮固定在底部，切换页面时仍可操作。

切离连接页或最小化窗口时，界面暂停刷新电平和计时。返回连接页后会显示会话的当前状态。

标题栏、系统菜单、缩放边框和窗口按钮由 Windows 提供。实色背景和桌面控件用于精简空闲时的渲染开销。在「设置 → 应用主题」可选择浅色、深色或跟随 Windows，原有主题偏好继续有效。

窗口按显示器 DPI 缩放，小工作区会限制窗口尺寸，页面内容可滚动。

## 构建和验证

运行 `scripts/build.ps1 -Target Windows` 会将 x64 自包含程序输出到 `artifacts/windows-winforms/`。完整解压 ZIP 后运行 `LinkMic.exe`，.NET Desktop Runtime 随包提供。

运行 `scripts/verify-windows.ps1` 可检查配对存储、输出路由、RNNoise、主题切换及接收和断开。窗口检查覆盖标题栏深浅色、最小化、最大化、还原，以及最小尺寸下的底部操作按钮。结果与预览写入 `artifacts/tests/`。

[Windows Forms 官方文档](https://learn.microsoft.com/dotnet/desktop/winforms/)
