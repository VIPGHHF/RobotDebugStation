# Robot Debug Station

面向轮腿机器人控制调试的本地 Windows 工作台：接收 UDP 遥测、回放 CSV、
绘制多通道波形、计算频谱、执行可解释健康评分，并对 LQR 位置漂移和自适应
积分给出趋势预测。

项目地址：<https://github.com/VIPGHHF/RobotDebugStation>

[![build-and-test](https://github.com/VIPGHHF/RobotDebugStation/actions/workflows/build.yml/badge.svg)](https://github.com/VIPGHHF/RobotDebugStation/actions/workflows/build.yml)

![Robot Debug Station 0.3.2](docs/robot_debug_station_0.3.2.png)

## 为什么做这个工具

机器人调参经常同时出现“数据不对”和“控制器不对”两类问题。只看串口数字
很难判断一次测试是否可信，也很难把一个漂移事件拆成可复查的证据。

Robot Debug Station 的核心原则是：

1. **先证明数据可信，再讨论控制效果。**
2. **健康检查必须可解释。** 每一项都给出实测值、判据和建议。
3. **LQR 与 PID 必须分开。** `scale=0` 或 `lqr_active=0` 的数据不会冒充 LQR 结论。
4. **原始数据留在本地。** 程序不需要云服务或账号。

## 功能

- 兼容 `152 / 155 / 157` 字节 UDP 遥测帧，未知长度会显式报错。
- CSV 回放，兼容旧版字段，并自动规范化关节指令字段。
- 多通道波形：缩放、平移、游标读数、分轨显示。
- Hann 窗 FFT、主峰与分带能量。
- 可解释健康评分：
  - 实测值；
  - 判据；
  - 处置建议；
  - 总分、等级和 LQR 专项分。
- LQR 专项分析：
  - `lqr_active / gate_block / x_sat / scale_zero` 状态位；
  - `x_pos_mm` 近 10 秒回归；
  - 2 cm 越界时间预测；
  - 持续发散告警；
  - `trim_int` 收敛判断；
  - 车身速度 `v_ms` 派生。
  - 有符号位移 `∫v_ms dt`、路径长和速率。
- 当前视口 PNG 导出，标题包含会话名、固件 SHA、时间范围、通道、峰值和 σ。
- 会话导出：`samples.csv`、`manifest.json`、`events.jsonl`。
- 本地只读 MCP stdio 服务，可供 Codex、WorkBuddy 或其他 Agent 调用。
- 可切换主题、默认通道、连接地址和回放速度。

## 直接运行

运行环境：

- Windows 10/11 x64；
- .NET Framework 4.8；
- 无需 Python、Qt、numpy 或网络服务。

从 [Releases](https://github.com/VIPGHHF/RobotDebugStation/releases) 下载
`RobotDebugStation-v0.3.2-win64.zip`，解压后双击：

```text
RobotDebugStation.exe
```

程序没有代码签名，首次运行可能出现 Windows SmartScreen 提示。

## 快速开始

1. 打开程序，默认载入内置历史样本。
2. 点击“打开 CSV”载入已有遥测。
3. 或点击“连接 UDP”，输入机器人 IP；默认监听端口为 `8888`。
4. 在左侧勾选 1–8 个通道。
5. 滚轮缩放，左键拖动，双击复位。
6. 在“健康”页查看评分、LQR 状态和趋势预测。
7. 点击“波形 PNG”导出当前视口。

常用快捷键：

| 快捷键 | 功能 |
|---|---|
| `Ctrl+O` | 打开 CSV |
| `Ctrl+E` | 导出会话 |
| `Ctrl+Shift+E` | 导出当前视口 PNG |
| `Ctrl+1` | 波形 |
| `Ctrl+2` | 频谱 |
| `Ctrl+3` | 健康 |
| `Ctrl+4` | 统计 |
| `Ctrl+,` | 界面与 MCP 设置 |
| `F5` | 连接/断开 UDP |

## 构建

需要 Windows、.NET SDK 和 .NET Framework 4.8 Developer Pack。

```powershell
.\Build.ps1
```

构建产物：

```text
dist\RobotDebugStation\RobotDebugStation.exe
dist\RobotDebugStation\RobotDebugStation.Mcp.exe
```

## 测试

基础构建、MCP、协议和渲染测试：

```powershell
.\tests\smoke-test.ps1
.\tests\protocol-regression.ps1
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\gui-render-test.ps1
```

LQR 历史回归需要你自己的 `t32_p2c.csv`、`t32_long.csv` 和
`t30_final_dryrun.csv`：

```powershell
$env:WHEEL_ROBOT_TELEMETRY_LOGS = "D:\path\to\logs"
.\tests\lqr-regression.ps1
```

测试会确认：

- 152 / 155 / 157 字节帧均可解析；
- `trim_int` 的有符号小端与 0.01° 单位换算正确；
- 旧数据不会被误判为 LQR；
- 正常短测与长时间越界漂移能得到相反结论；
- PNG 可以正常生成。

## UDP 遥测协议

默认端口：`8888`。当前支持三种长度。

### 152 字节

基础遥测，包含 IMU、轮速、关节反馈、错误位、温度、CAN RX 指标。

### 155 字节

在 152 字节后追加：

```text
lqr_state      uint8
x_pos_mm       int16 little-endian, 0.1 mm/LSB
```

`lqr_state` 位定义：

| bit | 含义 |
|---|---|
| 0 | LQR 生效 |
| 1 | 接管门限拦截 |
| 2 | 位置状态饱和 |
| 3 | `scale=0`，当前为 PID |

### 157 字节

在 155 字节后追加：

```text
trim_int       int16 little-endian, 0.01°/LSB
```

UI 将 `trim_int` 显示为度，同时保留 `trim_int_raw` 用于协议核对。

Python `struct` 格式：

```python
FMT = "<2sH16fIBBBfI4B4B4BI4f4f4IIBBhh"
```

长度为 157 字节，业务字段 52 个。

## 健康评分与 LQR 解释

健康报告不会只给一个总分。每个检查项都包含：

```text
measured / criterion / advice
```

LQR 检查仅在 `up_start=1` 的窗口内建立，并以 `lqr_active=1` 的样本计算趋势。

主要判据：

- LQR 生效占比 ≥ 95%；
- 门限拦截 ≤ 5%；
- 稳态位置饱和 ≤ 10%，且稳态 `|x_pos|` 不超过 2 cm；
- 启动窗口不得混入 `scale_zero=1` 的 PID 帧；
- 长时间测试的位移速率用 `∫v_ms dt` 计算，必须 ≤ 0.5 cm/min；
- Pitch σ ≤ 0.5°；
- `trim_int` 末 10 秒斜率绝对值 < 0.02°/s，且未贴 ±2° 限幅。

对不超过 60 秒的测试，使用有符号位移 `|∫v_ms dt| ≤ 2 cm` 判断；
更长的测试按积分位移速率判断。T33 的前 30 秒是学习期，正式位置判据
只对 `trim_int` 收敛后的稳态窗口生效。

这些判据是工程门禁，不是控制理论定理。修改阈值时应当同时更新测试和交接记录。

## MCP

MCP 服务是独立控制台程序：

```text
RobotDebugStation.Mcp.exe --mcp-stdio
```

主要工具：

| 工具 | 作用 |
|---|---|
| `get_app_status` | 读取 GUI 最近状态、视口、通道和评分 |
| `list_channels` | 读取完整字段注册表 |
| `analyze_csv` | 执行健康检查、统计、FFT 和 LQR 趋势分析 |
| `health_check` | 只执行健康门禁 |
| `list_sessions` | 列出已导出的会话 |
| `read_session_manifest` | 读取会话 manifest |

`health_check` 和 `analyze_csv` 都返回 `lqr_trend`，其中包括：

- 当前 `x_pos_mm`；
- 有符号积分位移、路径长和位移速率；
- 近 10 秒斜率；
- 2 cm 越界时间；
- 发散标志；
- LQR 生效、门限拦截、位置饱和、PID 混入比例；
- `trim_int` 数值、斜率、收敛和限幅状态；
- `v_ms` 中位数和最大值。

配置示例：

```text
mcp.codex.toml.example
mcp.workbuddy.json.example
```

## 数据位置

```text
%LOCALAPPDATA%\RobotDebugStation\state.json
%LOCALAPPDATA%\RobotDebugStation\field_registry.json
%USERPROFILE%\Documents\RobotDebugStation\Sessions\
%USERPROFILE%\Documents\RobotDebugStation\Plots\
```

程序不上传遥测，不含云服务。唯一的联网操作是接收或探测机器人 UDP 遥测。

## 目录结构

```text
RobotDebugStation.csproj       WinForms GUI
RobotDebugStation.Mcp.csproj   MCP stdio 服务
TelemetryReceiver.cs           UDP 帧解析
CsvData.cs                     CSV 回放与派生量
FieldRegistry.cs               字段单位、语义和颜色
HealthEvaluator.cs             通用与 LQR 健康评分
LqrAnalysis.cs                 LQR 趋势和预测
Analysis.cs                    统计与 FFT
PlotControl.cs                 波形、频谱与 PNG 渲染
SessionStore.cs                状态、manifest 与会话导出
McpServer.cs                   JSON-RPC 工具
tests\                         协议、MCP、LQR 和渲染回归
```

## 安全边界

本工具是只读调试器。MCP 不发送机器人运动命令，也不会使能电机。

轮腿机器人包含高功率电池、轮毂电机和运动机构。实机调试时仍必须：

- 放稳后再上电；
- 需要使能时确认周围无人、无易损物；
- 换地面、换电池或修改控制参数前先保存一份可信会话；
- 不把 `Degraded` 数据用于参数优劣结论；
- 不把“程序能出图”当成“控制律已经验证通过”。

## 第三方与许可

本项目源码使用 [MIT License](LICENSE)。

贡献指南见 [CONTRIBUTING.md](CONTRIBUTING.md)。

版本记录见 [CHANGELOG.md](CHANGELOG.md)。

界面中的 Fluent Emoji 3D 图标来自
[microsoft/fluentui-emoji](https://github.com/microsoft/fluentui-emoji)，
按 MIT License 使用，详见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

内置 `Samples/baseline_now.csv` 是轮腿机器人调试样本，仅用于软件演示和回归。
