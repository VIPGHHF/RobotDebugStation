using System;
using System.Collections.Generic;
using System.Linq;

namespace RobotDebugStation
{
    internal static class FieldRegistry
    {
        private static readonly Dictionary<string, FieldSpec> ByKey;
        private static readonly List<FieldSpec> Ordered;
        private static readonly Dictionary<string, string> HeaderAliases;

        static FieldRegistry()
        {
            Ordered = new List<FieldSpec>();
            HeaderAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "q1", "q1_cmd" },
                { "q2", "q2_cmd" },
                { "q3", "q3_cmd" },
                { "q4", "q4_cmd" }
            };

            Add("pitch", "Pitch", "IMU", "deg", "机身俯仰角。历史 CSV 与当前 152 字节帧均为角度，不是弧度。", "#FFB86C");
            Add("roll", "Roll", "IMU", "deg", "机身横滚角。", "#FF79C6");
            Add("gyroY", "Gyro Y", "IMU", "deg/s", "俯仰轴角速度，单位为度/秒。", "#8BE9FD");
            Add("gyroY_raw", "Gyro Y Raw", "IMU", "deg/s", "未去零偏的俯仰轴角速度。", "#6272A4");
            Add("gyroZ", "Gyro Z", "IMU", "deg/s", "偏航轴角速度。", "#BD93F9");
            Add("fb", "Feedback", "Controller", "", "控制器反馈量，旧帧含义请参考固件版本。", "#F1FA8C", SignalRole.Diagnostic);
            Add("steer", "Steer", "Controller", "rad", "转向控制量。", "#50FA7B");
            Add("legH", "Leg Height", "Kinematics", "mm", "腿部高度命令/状态。旧数据中的单位和零点依固件版本而异。", "#8BE9FD");
            Add("w1t", "Wheel 1 Target", "Wheels", "rad/s", "平衡环输出的轮速目标，不是纯速度指令。", "#50FA7B", SignalRole.Command);
            Add("w2t", "Wheel 2 Target", "Wheels", "rad/s", "平衡环输出的轮速目标，不是纯速度指令。", "#FF5555", SignalRole.Command);
            Add("vel1", "Wheel 1 Motor Vel", "Wheels", "rad/s", "电机端速度。输出端换算为 -vel1 / 5.7。", "#50FA7B", SignalRole.Feedback);
            Add("vel2", "Wheel 2 Motor Vel", "Wheels", "rad/s", "电机端速度。输出端换算为 -vel2 / 5.7。", "#FF5555", SignalRole.Feedback);
            Add("vel1_out", "Wheel 1 Output Vel", "Wheels", "rad/s", "派生量：-vel1 / 5.7。", "#50FA7B", SignalRole.Derived, true);
            Add("vel2_out", "Wheel 2 Output Vel", "Wheels", "rad/s", "派生量：-vel2 / 5.7。", "#FF5555", SignalRole.Derived, true);
            Add("v_ms", "Body Velocity", "Wheels", "m/s", "派生量：-((vel1+vel2)/2)/5.7*0.069，前进为正。", "#8BE9FD", SignalRole.Derived, true);

            Add("q1_cmd", "Joint 1 Command", "Joints", "rad", "关节 1 指令值，不是实测值。", "#FFB86C", SignalRole.Command);
            Add("q2_cmd", "Joint 2 Command", "Joints", "rad", "关节 2 指令值，不是实测值。", "#8BE9FD", SignalRole.Command);
            Add("q3_cmd", "Joint 3 Command", "Joints", "rad", "关节 3 指令值，不是实测值。", "#BD93F9", SignalRole.Command);
            Add("q4_cmd", "Joint 4 Command", "Joints", "rad", "关节 4 指令值，不是实测值。", "#F1FA8C", SignalRole.Command);
            Add("q1_fb", "Joint 1 Feedback", "Joints", "rad", "关节 1 实测角度。", "#FFB86C", SignalRole.Feedback);
            Add("q2_fb", "Joint 2 Feedback", "Joints", "rad", "关节 2 实测角度。", "#8BE9FD", SignalRole.Feedback);
            Add("q3_fb", "Joint 3 Feedback", "Joints", "rad", "关节 3 实测角度。", "#BD93F9", SignalRole.Feedback);
            Add("q4_fb", "Joint 4 Feedback", "Joints", "rad", "关节 4 实测角度。", "#F1FA8C", SignalRole.Feedback);
            Add("dq1_fb", "Joint 1 Velocity", "Joints", "rad/s", "关节 1 实测速度；12 位量化静止时约为 -0.01099。", "#FFB86C", SignalRole.Feedback);
            Add("dq2_fb", "Joint 2 Velocity", "Joints", "rad/s", "关节 2 实测速度；12 位量化静止时约为 -0.01099。", "#8BE9FD", SignalRole.Feedback);
            Add("dq3_fb", "Joint 3 Velocity", "Joints", "rad/s", "关节 3 实测速度；12 位量化静止时约为 -0.01099。", "#BD93F9", SignalRole.Feedback);
            Add("dq4_fb", "Joint 4 Velocity", "Joints", "rad/s", "关节 4 实测速度；12 位量化静止时约为 -0.01099。", "#F1FA8C", SignalRole.Feedback);

            Add("t_ms", "Robot Time", "Time", "ms", "机器人毫秒时间戳。", "#6272A4", SignalRole.State);
            Add("seq", "Sequence", "Time", "count", "遥测序号。", "#6272A4", SignalRole.State);
            Add("up_start", "Up Started", "Status", "bool", "机器狗/平衡控制器启动状态。", "#50FA7B", SignalRole.State, false, true);
            Add("eh_flag", "EH Flag", "Status", "bool", "固件扩展状态位。", "#F1FA8C", SignalRole.State, false, true);
            Add("gyro_ok", "Gyro OK", "Status", "bool", "陀螺仪健康状态。", "#50FA7B", SignalRole.State, false, true);
            Add("gyroY_off", "Gyro Y Offset", "IMU", "deg/s", "陀螺仪 Y 轴零偏估计。", "#8BE9FD", SignalRole.State);
            Add("imu_cnt", "IMU Count", "IMU", "count", "IMU 累计采样计数。", "#6272A4", SignalRole.State);
            Add("can_tx_fail", "CAN TX Fail", "CAN", "count", "CAN 发送失败累计数。", "#FF5555", SignalRole.Diagnostic);
            Add("rx_missed", "CAN RX Missed", "CAN", "count", "CAN 接收漏帧累计数。", "#FF5555", SignalRole.Diagnostic);
            Add("rx_fill", "CAN Queued", "CAN", "frames", "CAN 接收队列残留量。", "#FFB86C", SignalRole.Diagnostic);
            Add("frame_len", "Frame Length", "LQR", "bytes", "原始遥测帧长度；支持 152、155、157 字节。", "#A8B3C7", SignalRole.State);
            Add("lqr_state", "LQR State Raw", "LQR", "bits", "原始状态位：bit0 生效、bit1 门限拦截、bit2 位置饱和、bit3 scale=0。", "#A8B3C7", SignalRole.State);
            Add("x_pos_mm", "Position State", "LQR", "mm", "位置积分状态，固件限幅为 ±100 mm。", "#BD93F9", SignalRole.State);
            Add("trim_int", "Adaptive Trim", "LQR", "deg", "参考通道自适应积分，固件限幅为 ±2.0°。", "#F1FA8C", SignalRole.State);
            Add("trim_int_raw", "Adaptive Trim Raw", "LQR", "count", "T33 原始 int16，单位 0.01°；用于协议核对。", "#6272A4", SignalRole.Diagnostic, true);
            Add("lqr_active", "LQR Active", "LQR", "bool", "派生位：lqr_state.bit0。", "#50FA7B", SignalRole.Derived, true, true);
            Add("gate_block", "Gate Blocked", "LQR", "bool", "派生位：lqr_state.bit1。", "#FFB86C", SignalRole.Derived, true, true);
            Add("x_sat", "Position Saturated", "LQR", "bool", "派生位：lqr_state.bit2。", "#FF5555", SignalRole.Derived, true, true);
            Add("scale_zero", "LQR Disabled", "LQR", "bool", "派生位：lqr_state.bit3；为 1 表示当前走 PID。", "#6272A4", SignalRole.Derived, true, true);

            for (int i = 1; i <= 4; i++)
            {
                Add("err" + i, "Joint " + i + " Error", "Faults", "code", "关节 " + i + " 错误码；非零表示故障。", "#FF5555", SignalRole.Diagnostic);
                Add("tmos" + i, "Motor " + i + " MOS Raw", "Thermal", "raw", "MOS 温度原始字节；摄氏度 = raw * 100 / 255。", "#FFB86C", SignalRole.Diagnostic);
                Add("tmot" + i, "Motor " + i + " Temp Raw", "Thermal", "raw", "电机温度原始字节；摄氏度 = raw * 100 / 255。", "#FFB86C", SignalRole.Diagnostic);
                Add("tmos" + i + "_c", "Motor " + i + " MOS", "Thermal", "degC", "派生量：MOS 原始字节换算为摄氏度。", "#FFB86C", SignalRole.Derived, true);
                Add("tmot" + i + "_c", "Motor " + i + " Temp", "Thermal", "degC", "派生量：电机原始字节换算为摄氏度。", "#FFB86C", SignalRole.Derived, true);
                Add("rx" + i, "Joint " + i + " RX Count", "CAN", "count", "关节 " + i + " CAN 接收累计计数。", "#8BE9FD", SignalRole.Diagnostic);
            }

            ByKey = Ordered.ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
        }

        private static void Add(
            string key,
            string displayName,
            string group,
            string unit,
            string description,
            string color,
            SignalRole role = SignalRole.State,
            bool derived = false,
            bool isBoolean = false)
        {
            Ordered.Add(new FieldSpec
            {
                Key = key,
                RawName = key,
                DisplayName = displayName,
                Group = group,
                Unit = unit,
                Description = description,
                Color = color,
                Role = role,
                IsDerived = derived,
                IsBoolean = isBoolean
            });
        }

        public static IList<FieldSpec> All
        {
            get { return Ordered.AsReadOnly(); }
        }

        public static FieldSpec Get(string key)
        {
            FieldSpec spec;
            if (ByKey.TryGetValue(key ?? "", out spec))
                return spec;

            return new FieldSpec
            {
                Key = key ?? "",
                RawName = key ?? "",
                DisplayName = key ?? "",
                Group = "Other",
                Unit = "",
                Description = "未登记字段。单位和语义尚未校验。",
                Role = SignalRole.Diagnostic,
                Color = "#A8B3C7"
            };
        }

        public static string NormalizeHeader(string header)
        {
            string clean = (header ?? "").Trim().TrimStart('\uFEFF');
            string alias;
            return HeaderAliases.TryGetValue(clean, out alias) ? alias : clean;
        }

        public static IEnumerable<FieldSpec> AvailableFor(DataSet data)
        {
            if (data == null)
                return Enumerable.Empty<FieldSpec>();
            return data.Channels.Keys
                .Select(Get)
                .OrderBy(x => GroupOrder(x.Group))
                .ThenBy(x => x.DisplayName);
        }

        private static int GroupOrder(string group)
        {
            switch (group)
            {
                case "Controller": return 0;
                case "IMU": return 1;
                case "Kinematics": return 2;
                case "Wheels": return 3;
                case "Joints": return 4;
                case "CAN": return 5;
                case "LQR": return 6;
                case "Faults": return 7;
                case "Thermal": return 8;
                case "Status": return 9;
                case "Time": return 10;
                default: return 11;
            }
        }
    }
}
