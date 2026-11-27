# Robot Debug Station 0.3.2

双击 `RobotDebugStation.exe` 运行。内置历史样本会自动载入。

当前功能：

- CSV 回放；
- 152 / 155 / 157 字节 UDP 遥测；
- LQR 状态指示、`trim_int` 和 2 cm 越界预测；
- 多通道波形、缩放、拖动和游标；
- FFT 主峰与分带能量；
- 可解释健康评分与 LQR 专项评分；
- 当前视口 PNG 导出（含固件 SHA、时间窗、通道、峰值/σ）；
- 可复现会话导出；
- 本地只读 MCP 服务。
- 圆角按钮、渐变标题栏和可切换的可爱科技主题。

## 运行要求

- Windows 10/11 x64；
- .NET Framework 4.8（Windows 10 1903 以后通常已内置）；
- 不需要 Python 或联网服务。

程序没有代码签名，首次运行可能出现 Windows SmartScreen 提示。

## MCP

已为当前目录生成：

- `mcp.codex.toml`
- `mcp.workbuddy.json`

如果移动了整个文件夹，在本目录运行：

```powershell
.\Register-MCP.ps1
```

MCP 服务命令：

```text
RobotDebugStation.Mcp.exe --mcp-stdio
```

详细开发交接见 `WORKBUDDY_HANDOFF.md`。
0.2.1 修复说明见 `CODEX_HANDOFF_0.2.1.md`。

## 数据位置

```text
%LOCALAPPDATA%\RobotDebugStation\state.json
%LOCALAPPDATA%\RobotDebugStation\field_registry.json
%USERPROFILE%\Documents\RobotDebugStation\Sessions\
%USERPROFILE%\Documents\RobotDebugStation\Plots\
```
