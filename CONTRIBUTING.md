# Contributing

感谢使用和参与 Robot Debug Station。

## 提交问题

提交 Issue 时请尽量包含：

- Windows 版本；
- Robot Debug Station 版本；
- 固件版本与 SHA256；
- 帧长；
- 复现步骤；
- 健康页截图或 `manifest.json`。

不要上传含个人信息、凭据或无关原始日志的数据包。

## 提交代码

1. 从最新 `main` 创建分支；
2. 保持字段注册表是单位和语义的单一来源；
3. 新增遥测字段只能追加，不能重排已有字段；
4. 控制结论必须有对应数据窗口，不得把 PID 数据写成 LQR 结论；
5. 提交前运行：

```powershell
.\Build.ps1
.\tests\smoke-test.ps1 -McpExe .\dist\RobotDebugStation\RobotDebugStation.Mcp.exe
.\tests\protocol-regression.ps1 -Exe .\dist\RobotDebugStation\RobotDebugStation.exe
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\gui-render-test.ps1
```

涉及 LQR 评分时，还应使用自己的遥测日志运行：

```powershell
.\tests\lqr-regression.ps1 -TelemetryLogs "D:\path\to\logs"
```

## 许可

提交的代码视为按 MIT License 贡献。
