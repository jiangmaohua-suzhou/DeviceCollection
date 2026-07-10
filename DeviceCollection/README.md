# 多协议设备采集上位机（DeviceCollection）

基于 **.NET 8 + WPF** 的工业设备数据采集上位机学习项目。支持多种通信协议并发采集、断线自动重连、心跳检测，数据写入 **InfluxDB** 时序数据库，并提供实时曲线、故障告警与历史数据 Excel 导出功能。

> 本项目面向个人学习，代码中包含详细中文注释，建议结合源码阅读。

---

## 功能特性

| 功能 | 说明 |
|------|------|
| 多协议采集 | Modbus TCP、TCP 文本、MQTT |
| 并发调度 | `Channel<T>` + `SemaphoreSlim` 实现多设备并发与背压控制 |
| 断线重连 | 连接失败或心跳异常后自动等待并重连 |
| 心跳检测 | 每轮采集前执行协议层心跳探测 |
| 时序存储 | 采集数据写入 InfluxDB 2.x |
| 实时曲线 | LiveCharts 多参数折线图 |
| 故障告警 | 参数超阈值触发告警，支持确认与清空 |
| 历史导出 | 从 InfluxDB 或内存曲线缓存导出 Excel |
| 模拟模式 | 无需真实硬件即可运行调试 |

---

## 技术栈

| 类别 | 技术 |
|------|------|
| 框架 | .NET 8、WPF |
| 架构 | MVVM（CommunityToolkit.Mvvm） |
| 依赖注入 | Microsoft.Extensions.DependencyInjection |
| 时序库 | InfluxDB.Client 4.x |
| 图表 | LiveChartsCore.SkiaSharpView.WPF |
| Excel | ClosedXML |
| MQTT | MQTTnet |

---

## 项目结构

```
DeviceCollection/
├── Models/                     # 数据模型与配置类
│   ├── Enums.cs                # 连接状态、协议类型、告警级别
│   ├── DeviceConfig.cs         # 设备/采集/InfluxDB 配置
│   └── DeviceDataPoint.cs      # 采集数据点、运行时状态、告警记录
│
├── Protocols/                  # 通信协议层（策略模式）
│   ├── IDeviceProtocol.cs      # 协议统一接口
│   ├── ModbusTcpProtocol.cs    # Modbus TCP（功能码 0x03）
│   ├── TcpTextProtocol.cs      # TCP 文本协议
│   ├── MqttProtocol.cs         # MQTT JSON 遥测
│   └── ProtocolFactory.cs      # 协议工厂
│
├── Services/                   # 业务服务层
│   ├── DeviceCollectionService.cs  # ★ 采集核心（Channel + SemaphoreSlim）
│   ├── InfluxDbService.cs      # InfluxDB 读写
│   ├── AlarmService.cs         # 阈值告警
│   ├── ExcelExportService.cs   # Excel 导出
│   └── ConfigurationLoader.cs  # 加载 appsettings.json
│
├── ViewModels/                 # MVVM 视图模型
│   ├── MainViewModel.cs        # 主窗口逻辑
│   └── DeviceItemViewModel.cs  # 设备/告警列表项
│
├── Converters/                 # WPF 值转换器
│   └── ValueConverters.cs
│
├── App.xaml / App.xaml.cs      # 应用入口与 DI 容器
├── MainWindow.xaml             # 主界面
└── appsettings.json            # 运行配置
```

---

## 架构设计

### 整体数据流

```
┌─────────────────────────────────────────────────────────────────┐
│                        WPF 主界面 (MainWindow)                   │
│   设备状态列表  │  实时曲线图  │  告警面板  │  工具栏操作        │
└────────────┬───────────────────────┬────────────────────────────┘
             │ 事件通知               │ 查询/导出
             ▼                        ▼
┌────────────────────┐      ┌──────────────────┐
│ DeviceCollection   │      │  InfluxDbService │
│ Service            │─────▶│  AlarmService    │
│ (采集调度核心)      │      │  ExcelExport     │
└─────────┬──────────┘      └──────────────────┘
          │
          │ Channel<DeviceDataPoint>
          ▼
┌─────────────────────────────────────────────────────────────────┐
│  DeviceWorker × N（每个设备一个长期运行任务）                      │
│  ┌──────────┐  ┌──────────┐  ┌──────────┐                       │
│  │ Modbus   │  │ TCP Text │  │  MQTT    │  ← IDeviceProtocol    │
│  └──────────┘  └──────────┘  └──────────┘                       │
│       ▲ SemaphoreSlim 限制同时连接/读数的设备数                   │
└─────────────────────────────────────────────────────────────────┘
```

### Channel + SemaphoreSlim 并发模型

这是本项目的核心学习点，实现在 `Services/DeviceCollectionService.cs`：

```
多个 DeviceWorker（生产者）
        │
        │  await _dataChannel.Writer.WriteAsync(point)
        ▼
┌───────────────────────────┐
│  Channel 有界队列 (1000)   │  ← FullMode.Wait，队列满时背压
└───────────────────────────┘
        │
        │  await foreach (ReadAllAsync)
        ▼
单一 Consumer 任务
  → 写 InfluxDB
  → 告警检测
  → 通知 UI 刷新曲线

SemaphoreSlim(MaxConcurrentDevices)
  → 限制同时执行「连接 + 心跳 + 读数」的设备数
  → 采集间隔与重连等待期间不占用槽位
```

**单设备 Worker 生命周期：**

```
循环 {
  ① SemaphoreSlim.WaitAsync()      // 获取并发许可
  ② 连接（失败 → 标记 Faulted → 释放许可 → 等待重连）
  ③ 心跳检测（失败 → 断开 → 重连）
  ④ 读取参数 → 写入 Channel
  ⑤ SemaphoreSlim.Release()        // 释放许可
  ⑥ Task.Delay(采集间隔)
}
```

---

## 快速开始

### 环境要求

- Windows 10/11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Visual Studio 2022 或 VS Code（可选）
- InfluxDB 2.x（可选，未配置时采集与曲线仍可用，仅持久化跳过）

### 编译运行

```powershell
cd DeviceCollection
dotnet restore
dotnet build
dotnet run
```

启动后点击 **「▶ 开始采集」**，默认 3 台模拟设备将开始产生数据，中间区域可看到实时曲线。

### 配置 InfluxDB（可选）

使用 Docker 快速启动：

```powershell
docker run -d --name influxdb -p 8086:8086 influxdb:2
```

浏览器访问 `http://localhost:8086`，完成初始化后获取 Token，修改 `appsettings.json`：

```json
"InfluxDB": {
  "Url": "http://localhost:8086",
  "Token": "你的实际Token",
  "Org": "device-collection",
  "Bucket": "device_metrics"
}
```

**InfluxDB 数据模型：**

| 字段 | 值 |
|------|-----|
| Measurement | `device_metric` |
| Tags | `device_id`, `device_name`, `parameter`, `protocol`, `unit` |
| Field | `value` (double) |
| Timestamp | UTC 纳秒精度 |

---

## 配置说明（appsettings.json）

### 采集引擎参数

```json
"Collection": {
  "MaxConcurrentDevices": 8,        // SemaphoreSlim 最大并发数
  "ChannelCapacity": 1000,          // Channel 队列容量
  "ReconnectIntervalSeconds": 5,      // 断线后重连等待秒数
  "HeartbeatIntervalSeconds": 10,     // 心跳间隔（预留）
  "HeartbeatTimeoutSeconds": 30,      // 心跳超时（预留）
  "ReadIntervalMilliseconds": 1000    // 每轮采集间隔（毫秒）
}
```

### 设备配置示例

```json
{
  "DeviceId": "modbus-sensor-01",
  "Name": "1号温度传感器",
  "Protocol": "ModbusTcp",           // ModbusTcp | TcpText | Mqtt
  "Host": "192.168.1.100",
  "Port": 502,
  "SlaveId": 1,                      // Modbus 从站地址
  "Topic": "factory/sensor/01",      // MQTT 专用
  "Enabled": true,
  "Simulate": false,                 // true=模拟数据，false=连接真实设备
  "Parameters": [
    {
      "Name": "Temperature",
      "Address": 0,                  // 寄存器地址
      "Unit": "°C",
      "AlarmHigh": 80,               // 高限告警（null=不启用）
      "AlarmLow": -10                // 低限告警
    }
  ]
}
```

---

## 协议说明

### Modbus TCP

- 文件：`Protocols/ModbusTcpProtocol.cs`
- 端口：默认 502
- 实现：功能码 `0x03` 读保持寄存器
- 模拟模式：温度 20~30°C，湿度 40~70%

### TCP 文本协议

- 文件：`Protocols/TcpTextProtocol.cs`
- 约定格式：`参数名=数值`，多条以 `;` 分隔
- 示例：`Pressure=123.45` 或 `Temp=25.0;Pressure=100.5`
- 心跳：发送 `PING\n`

### MQTT

- 文件：`Protocols/MqttProtocol.cs`
- 订阅 `Topic` 配置的主题
- 消息体为 JSON：`{"FlowRate": 12.5, "Temperature": 25.3}`
- 模拟模式：随机生成流量值

---

## 界面操作

| 操作 | 说明 |
|------|------|
| ▶ 开始采集 | 初始化 InfluxDB 连接并启动所有已启用设备 |
| ■ 停止采集 | 取消采集任务并释放资源 |
| 📊 加载历史 | 按选定设备/参数/时间范围从 InfluxDB 查询并刷新曲线 |
| 📥 导出 Excel | 导出历史数据为 `.xlsx`（无 InfluxDB 时导出内存曲线缓存） |
| 告警确认 | 单条告警点击「确认」标记已处理 |
| 清空 | 清除告警列表 |

---

## 学习路径

本项目按 **「能跑起来 → 看懂架构 → 动手改 → 独立扩展」** 四个阶段设计，建议按顺序学习。每阶段标注了对应源码文件、核心知识点和动手练习。

### 前置知识（建议具备）

| 领域 | 需要掌握的程度 | 说明 |
|------|----------------|------|
| C# 基础 | 熟练 | 类、接口、async/await、泛型、LINQ |
| .NET 多线程 | 入门 | Task、CancellationToken、lock |
| WPF 基础 | 入门 | XAML 布局、数据绑定、Command |
| 工业通信 | 零基础可学 | Modbus/MQTT 概念，阅读协议章节即可 |
| 数据库 | 零基础可学 | 了解「时序数据」概念即可 |

---

### 阶段一：跑通项目（约 1~2 小时）

**目标：** 成功编译运行，理解程序做了什么。

| 步骤 | 操作 |
|------|------|
| 1 | `dotnet run` 启动程序 |
| 2 | 点击「开始采集」，观察左侧设备状态变为「已连接」 |
| 3 | 观察中间实时曲线滚动 |
| 4 | 修改 `appsettings.json` 中 `AlarmHigh` 为 `20`，重启后看右侧是否出现温度告警 |
| 5 | 点击「导出 Excel」，检查生成的表格内容 |

**阅读文件：**

| 文件 | 关注点 |
|------|--------|
| `appsettings.json` | 设备列表、采集间隔、告警阈值如何配置 |
| `MainWindow.xaml` | 界面三区布局：设备列表 / 曲线 / 告警 |
| `README.md` 功能特性表 | 建立整体功能印象 |

**阶段检验：** 能向他人描述「这个上位机采集什么、存到哪里、界面分几块」。

---

### 阶段二：理解分层架构（约 3~5 小时）

**目标：** 弄清数据从设备到界面经历的完整链路。

**推荐阅读顺序：**

```
App.xaml.cs
    ↓ DI 容器注册了哪些服务？
ConfigurationLoader.cs + Models/DeviceConfig.cs
    ↓ 配置如何加载成对象？
DeviceCollectionService.cs
    ↓ 采集如何调度？（核心）
IDeviceProtocol.cs → ModbusTcpProtocol.cs
    ↓ 协议层如何抽象？
MainViewModel.cs
    ↓ UI 如何收到数据？
```

**各层职责速记：**

| 层级 | 目录 | 职责 | 设计模式 |
|------|------|------|----------|
| 表现层 | `ViewModels/`、`MainWindow.xaml` | 界面展示与用户交互 | MVVM |
| 服务层 | `Services/` | 采集调度、存储、告警、导出 | 单一职责 |
| 协议层 | `Protocols/` | 屏蔽不同通信协议差异 | 策略模式 + 工厂模式 |
| 模型层 | `Models/` | 配置、数据点、状态、告警 | 贫血模型 |

**动手练习：**

1. 在 `DeviceCollectionService.cs` 的 `ConsumeDataAsync` 中加一行日志，用 Visual Studio「输出」窗口观察 Consumer 消费顺序
2. 将 `ReadIntervalMilliseconds` 改为 `500` 和 `3000`，感受曲线刷新频率变化
3. 在 `MainViewModel.OnDataReceived` 设断点，单步跟踪一个数据点如何更新到曲线

**阶段检验：** 能画出「设备读数 → Channel → InfluxDB → UI 曲线」的数据流图。

---

### 阶段三：攻克并发与通信（约 5~8 小时）★ 核心

**目标：** 掌握 `Channel`、`SemaphoreSlim`、断线重连与协议实现。

#### 3.1 Channel 生产者-消费者

**精读文件：** `Services/DeviceCollectionService.cs`

| 代码位置 | 学习要点 |
|----------|----------|
| `Channel.CreateBounded` | 有界队列容量、`FullMode.Wait` 背压含义 |
| `DeviceWorkerAsync` 中 `WriteAsync` | 生产者：多设备并行写入 |
| `ConsumeDataAsync` 中 `ReadAllAsync` | 消费者：单线程顺序处理 |
| `Start()` / `StopAsync()` | 任务生命周期与 CancellationToken 取消 |

**思考题：**

- 为什么用 **单 Consumer** 而不是每个设备各自写 InfluxDB？
- 队列满了会发生什么？对设备 Worker 有什么影响？
- 如果把 `ChannelCapacity` 改为 `5` 并增加设备数，会出现什么现象？

#### 3.2 SemaphoreSlim 并发控制

**精读文件：** `Services/DeviceCollectionService.cs` → `DeviceWorkerAsync`

| 代码位置 | 学习要点 |
|----------|----------|
| `_concurrencyLimiter.WaitAsync()` | 获取许可，超出 `MaxConcurrentDevices` 时等待 |
| `finally` 中 `Release()` | 必须释放，否则死锁 |
| 采集 `Delay` 在 `Release` 之后 | 等待间隔不占用并发槽位 |

**动手练习：**

1. 将 `MaxConcurrentDevices` 改为 `1`，观察 3 台设备是否轮流采集
2. 将 `MaxConcurrentDevices` 改为 `20`，对比资源占用差异
3. 故意注释掉 `Release()`，观察程序卡死——理解 `finally` 的重要性

#### 3.3 断线重连与心跳

**精读文件：** `DeviceCollectionService.cs` + 各 `Protocols/*.cs`

```
连接失败 / 心跳失败
    → status.State = Faulted
    → protocol.DisconnectAsync()
    → await Delay(ReconnectIntervalSeconds)
    → 下一轮循环重新 ConnectAsync()
```

**动手练习：**

1. 将某设备 `Simulate` 改为 `false` 且 `Host` 填无效地址，观察左侧「故障」状态与重连计数
2. 阅读 `ModbusTcpProtocol.HeartbeatAsync`，理解「读一个寄存器作为探活」的思路

#### 3.4 协议实现

| 文件 | 重点学习 |
|------|----------|
| `IDeviceProtocol.cs` | 五个方法：Connect / Disconnect / Heartbeat / Read / Dispose |
| `ModbusTcpProtocol.cs` | MBAP 头 + 功能码 0x03 报文拼装与解析 |
| `TcpTextProtocol.cs` | Stream 读写、文本协议解析 |
| `MqttProtocol.cs` | 订阅回调、JSON 反序列化、线程安全（SemaphoreSlim） |
| `ProtocolFactory.cs` | 工厂模式：根据枚举创建实例 |

**阶段检验：** 能独立讲解 Channel 与 SemaphoreSlim 在本项目中的分工，并手写简化的伪代码。

---

### 阶段四：WPF、存储与告警（约 3~5 小时）

**目标：** 理解 MVVM 绑定、时序库写入与告警业务逻辑。

#### 4.1 MVVM 与 UI 更新

| 文件 | 学习要点 |
|------|----------|
| `App.xaml.cs` | `ServiceCollection` 注册与 `BuildServiceProvider` |
| `MainViewModel.cs` | `[ObservableProperty]`、`[RelayCommand]` 源生成器 |
| `MainViewModel.OnDataReceived` | 后台线程通过 `Dispatcher.BeginInvoke` 更新 UI |
| `MainWindow.xaml` | `{Binding}`、`Command`、`Converter` |
| `Converters/ValueConverters.cs` | 连接状态 → 颜色/文字 |

**动手练习：**

1. 在 `MainViewModel` 中新增 `TotalDataPointCount` 属性，绑定到状态栏显示累计采集条数
2. 修改 `GetSeriesColor` 更换曲线配色

#### 4.2 InfluxDB 时序存储

**精读文件：** `Services/InfluxDbService.cs`

| 方法 | 说明 |
|------|------|
| `WritePointAsync` | PointData 的 Measurement / Tag / Field 建模 |
| `QueryHistoryAsync` | Flux 查询语法：`range` → `filter` → 取 `value` 字段 |

**动手练习：**

1. 配置 Docker InfluxDB，采集 5 分钟后在 InfluxDB UI 的 Data Explorer 中查询 `device_metric`
2. 修改 Flux 查询，只查某一台设备的某一参数

#### 4.3 告警与导出

| 文件 | 学习要点 |
|------|----------|
| `AlarmService.cs` | 阈值判断、冷却期防重复告警、事件 `AlarmRaised` |
| `ExcelExportService.cs` | ClosedXML 创建工作表与样式 |

**动手练习：**

1. 给 `AlarmService` 增加「变化率告警」：连续两次读数差值超过 10 则告警
2. 导出 Excel 后检查时间列是否为本地时区

**阶段检验：** 能独立完成一个小功能（如状态栏计数、新告警规则）并正确更新 UI。

---

### 阶段五：独立扩展（进阶）

**目标：** 不依赖教程，自主添加新能力。

**推荐扩展题目（由易到难）：**

| 难度 | 练习题目 | 涉及技术 |
|------|----------|----------|
| ★ | 新增第 4 台模拟设备 | 配置文件 |
| ★★ | 设备列表增加「最后心跳时间」列 | MVVM 绑定 |
| ★★ | 采集日志写入本地 `.txt` 文件 | 文件 I/O、服务注入 |
| ★★★ | 实现串口 Modbus RTU 协议 | `System.IO.Ports`、CRC 校验 |
| ★★★ | 配置界面（不用改 JSON） | WPF 新窗口、配置回写 |
| ★★★★ | OPC UA 协议接入 | OPC Foundation SDK |
| ★★★★ | 用 Redis 替代 Channel 做分布式队列 | 消息中间件 |

**新增协议标准流程：**

```
1. Models/Enums.cs          → 添加 ProtocolType 枚举
2. Protocols/XxxProtocol.cs → 实现 IDeviceProtocol
3. ProtocolFactory.cs       → 注册创建逻辑
4. appsettings.json         → 添加设备配置
5. 测试 Simulate 模式       → 再切换真实设备
```

---

### 学习时间规划参考

| 阶段 | 内容 | 建议时长 |
|------|------|----------|
| 阶段一 | 跑通项目 | 1~2 小时 |
| 阶段二 | 分层架构 | 3~5 小时 |
| 阶段三 | 并发与通信 ★ | 5~8 小时 |
| 阶段四 | UI / 存储 / 告警 | 3~5 小时 |
| 阶段五 | 独立扩展 | 持续练习 |

> 总计约 **15~25 小时** 可掌握项目核心；阶段三建议反复阅读 `DeviceCollectionService.cs` 并对照调试。

### 推荐学习资源

| 主题 | 资源 |
|------|------|
| Channel | [Microsoft Docs: System.Threading.Channels](https://learn.microsoft.com/dotnet/core/extensions/channels) |
| SemaphoreSlim | [Microsoft Docs: SemaphoreSlim 类](https://learn.microsoft.com/dotnet/api/system.threading.semaphoreslim) |
| Modbus 协议 | [Modbus Organization 规范](https://modbus.org/docs/Modbus_Application_Protocol_V1_1b3.pdf) |
| InfluxDB Flux | [InfluxDB Flux 语法](https://docs.influxdata.com/flux/v0/) |
| WPF MVVM | [CommunityToolkit.Mvvm 文档](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) |
| MQTT | [MQTTnet GitHub](https://github.com/dotnet/MQTTnet) |

---

## 扩展指南

### 新增协议

1. 在 `Models/Enums.cs` 的 `ProtocolType` 中添加枚举值
2. 新建类实现 `IDeviceProtocol` 接口
3. 在 `ProtocolFactory.Create()` 中注册
4. 在 `appsettings.json` 中添加设备配置

### 新增告警规则

修改 `Services/AlarmService.cs` 的 `Evaluate()` 方法，或扩展 `ParameterConfig` 增加更多阈值字段。

---

## 常见问题

**Q: 没有 InfluxDB 能运行吗？**

可以。InfluxDB 连接失败时仅跳过持久化，模拟采集、实时曲线、内存导出仍正常工作。

**Q: 如何连接真实 Modbus 设备？**

将对应设备的 `Simulate` 设为 `false`，填写正确的 `Host`、`Port`、`SlaveId` 和寄存器 `Address`。

**Q: 曲线没有数据？**

确认已点击「开始采集」，并检查左侧设备状态是否为「已连接」。

**Q: 告警不触发？**

检查 `Parameters` 中的 `AlarmHigh` / `AlarmLow` 是否配置，且当前模拟值是否超出阈值。

---

## 许可证

个人学习项目，可自由修改和使用。
