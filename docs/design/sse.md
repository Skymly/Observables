# 设计：Server-Sent Events（SSE）域

> 状态：0.6.0 连接恢复与共享契约。本文为维护者设计笔记；面向用户的使用文档见 Observables.Docs `sse.md`。

## 1. 动机与定位

`Observables.Sse` 补全「**HTTP 单向流**」边界：

| 域 | HTTP 语义 |
|----|-----------|
| RestAPI | request / response（一次性） |
| **SSE** | **server → client 单向事件流（长连接）** |
| WebSocket | 全双工 |

SSE（`text/event-stream`）是 `IObservable<T>` 的教科书场景：一条 HTTP 长连接持续推送「具名事件」，消费者按事件名订阅。接口面与 SignalR 的 `[HubOn]` 同构——**纯属性、纯消费**，无 client→server 方法。

工程骨架以 **WebSocket 域**为模板（interface-proxy 模式：`[Sse]` 接口 → 生成 `*GeneratedProxy` + `ModuleInitializer` 注册）。

## 2. 公共 API

### 属性

| 属性 | 目标 | 说明 |
|------|------|------|
| `[Sse]` | `interface` | 标记 SSE 代理接口 |
| `[SseEvent(string? eventName = null)]` | `property` | 订阅具名事件流；`eventName` 省略时匹配 SSE 默认事件类型 `"message"` |

SSE 是纯消费流：**接口仅含属性**。出现方法 → 诊断（见 §5）。

### 运行时入口

```csharp
namespace Observables.Sse;

public sealed class SseConnection
{
    public SseConnection(HttpClient httpClient, Uri endpoint);
    public SseConnection(HttpClient httpClient, Uri endpoint, SseConnectionOptions options);
    public SseConnection(HttpClient httpClient, Uri endpoint, int maxLineBytes, int maxEventBytes);
    public SseConnection(HttpClient httpClient, Uri endpoint, int maxLineBytes, int maxEventBytes, SseConnectionOptions options);
    public HttpClient HttpClient { get; }
    public Uri Endpoint { get; }
}

public static class SseService
{
    public static T For<T>(SseConnection connection);

    // 具名端点：名字来自 [Sse(endpointName)]
    public static void RegisterEndpoint(string name, SseConnection connection);
    public static T For<T>();
}
```

工厂入参为单一 `SseConnection`（绑定 `HttpClient` + 端点 `Uri`），与 WebSocket 的 `For<T>(ClientWebSocket)` 单参一致，使生成的注册委托保持 `Func<SseConnection, object>`。

具名端点：`[Sse(endpointName)]` 上的名字由 Parser 读出、随 `RegisterProxyName(Type, string)` 一起发到模块初始化器（生成物 `SseProxyNames.g.cs`），无参 `For<T>()` 据此查 `RegisterEndpoint` 注册的连接。名字走生成代码而不是运行期读特性，是因为域运行时要对 trim / AOT 分析器零告警。未写名字的接口仍只能走 `For<T>(SseConnection)`；解析未命名接口、或名字没注册过连接，都抛 `InvalidOperationException` 并在消息里点名缺的是哪一个。

### 消费者示例

```csharp
[Sse]
public interface IPriceFeed
{
    [SseEvent("price")]
    Observable<PriceTick> Prices { get; }   // R3；Reactive 包用 IObservable<PriceTick>

    [SseEvent]                               // 默认 "message" 事件
    Observable<string> Heartbeats { get; }
}

var conn = new SseConnection(httpClient, new Uri("https://example.com/stream"));
var feed = SseService.For<IPriceFeed>(conn);
feed.Prices.Subscribe(tick => Console.WriteLine(tick.Symbol));
```

## 3. 生成映射

每个 `[SseEvent("name")]` 属性生成：

```csharp
private global::R3.Observable<T>? _Prices;
public global::R3.Observable<T> Prices =>
    _Prices ??= global::Observables.Sse.SseObservable.FromEvent<T>(_connection, "price");
```

- R3 桥：`Observables.Sse.SseObservable.FromEvent<T>`。
- Reactive 桥：`Observables.Sse.Reactive.SystemReactiveSseAdapter.FromEvent<T>`（由 `ObservableReturnTypeParser` 按返回类型选择后端）。
- 注册：`ModuleInitializer` 调 `SseService.RegisterGeneratedFactory(typeof(IPriceFeed), static c => new PriceFeedGeneratedProxy(c))`。
- 两个接口声明同名属性时，代理通过显式接口实现保留各声明的事件名与序列缓存。调用方通过声明该属性的接口读取对应事件。事件名取自绑定到属性的 `SseEventAttribute`。

## 4. 协议与运行时

SSE 解析（`text/event-stream`，见 [WHATWG HTML §9.2](https://html.spec.whatwg.org/multipage/server-sent-events.html)）：

- 每条 HTTP 流使用 `GET`（`Accept: text/event-stream`，`HttpCompletionOption.ResponseHeadersRead`）。`204 No Content` 正常结束订阅。其余成功响应须为 `text/event-stream`。
- 解析器接受 LF、CRLF 和 CR。通过 `SseConnection` 可设置行与事件的 UTF-8 字节上限，两项默认均为 1 MiB。
- 行格式 `field: value`（值前单个空格可选）；`data` 多行以 `\n` 连接；空行派发一个事件。
- `event` 缺省时使用 `"message"`。以 `:` 开头的行是注释。
- payload 反序列化：`T == string` 直接取 `data`；其他类型走 `System.Text.Json`（**net8+**；`netstandard2.0` 仅支持 `string`，与 WebSocket 一致）。

默认每次订阅独立建立 HTTP 流，EOF 正常结束订阅。`SseConnectionOptions.AutoReconnect` 在 EOF 或网络中断后重连，其他 HTTP 状态错误和解析错误结束订阅。默认初始等待时间为 3 秒，连续中断逐次加倍，最长等待 30 秒。有效的 `retry:` 毫秒值调整重连基准，收到事件后重置退避。重连携带最后一个完整事件块的非空 ID，只有 ID 的完整块也更新此值。空 ID 清除续传位置。未结束的事件块和含 NUL 的 ID 不更新续传位置。`SseEvent.Id` 仍表示被派发块自己的 ID。

`ShareConnection` 让同一 `SseConnection` 实例上的同时订阅共享 HTTP 流，并按事件名派发。最后一个订阅取消时关闭流。单个订阅者的载荷错误仅结束该订阅。共享流按接收顺序通知订阅者，新订阅者从加入时开始收数据。`RequestHeaders` 在创建连接时复制，附在首次与后续请求上。`Accept` 与 `Last-Event-ID` 由运行时管理。自定义查询参数放在端点 URI。

解析逻辑置于运行时 `Observables.Sse.SseProtocol`（`public static`），R3 与 Reactive 两桥复用，避免重复实现。

## 5. 诊断（OBS8xxx）

| ID | 严重性 | 触发 | 归属 |
|----|--------|------|------|
| OBS8001 | Warning | `[Sse]` 接口成员无 `[SseEvent]` | 生成器 |
| OBS8002 | Error | 未引用消费者包 `Observables.Sse.R3` / `Observables.Sse.Reactive`（按生成器后端） | 生成器 |
| OBS8003 | Error | 不支持的返回类型 | 生成器 |
| OBS8004 | Error | `[SseEvent]` 标在方法上（须为属性） | 生成器 |
| OBS8005 | Error | `IObservable<T>` 需引用 `Observables.Sse.Reactive` | 生成器 |
| OBS8006 | Error | 生成器内部错误 | 生成器 |
| OBS8007 | Warning | `[Sse]` 接口为空 | Analyzer（`Observables.Analyzers`） |

`OBS8007` 复用 `EmptyProxyInterfaceAnalyzer`：在 `ProxyDomainCatalog` 登记 Sse 域 + `EmptySseInterface` 描述符即可。

## 6. 项目组成（克隆 WebSocket 模板）

```
Observables.Sse/
├── Observables.Sse/                          # 后端中立运行时（SseConnection/SseProtocol/SseService）
├── Observables.Sse.R3/                       # R3 桥（SseObservable）
├── Observables.Sse.Reactive/                 # System.Reactive 桥
├── Observables.Sse.SourceGenerators.Shared/  # shproj（新 GUID）+ Parser/Emitter/Models/诊断
├── Observables.Sse.R3.SourceGenerators/      # SSE_R3
├── Observables.Sse.Reactive.SourceGenerators/# SSE_REACTIVE
├── Observables.Sse.Package/                  # 产出 Observables.Sse.R3 / .Reactive 两包
├── Observables.Sse.R3.SourceGenerators.Tests/
├── Observables.Sse.Reactive.SourceGenerators.Tests/
├── Observables.Sse.Tests/                    # R3 E2E（内嵌 HttpListener SSE server）
└── Observables.Sse.Reactive.Tests/           # Reactive E2E
```

跨域登记：`eng/Observables.ProjectDefaults.props`（`/Observables.Sse/` 域文件夹）、`ProxyDomainCatalog`、`EmptyProxyInterfaceAnalyzer`、`Observables.slnx`（`/Sse/` 文件夹）、`eng/Observables.BuildManifest.json`，以及 `eng/nuget-smoke/Sse.{R3,Reactive}.Consumer`。

三个运行时程序集按后端分层（[ADR-003](../adr/ADR-003-backend-neutral-domain-runtime.md)）：

| 程序集 | 依赖 | 进哪个包 |
|--------|------|----------|
| `Observables.Sse` | 无后端依赖 | 两个包都进 |
| `Observables.Sse.R3`（`SseObservable`） | 上面那个 + R3 | 仅 `Observables.Sse.R3` |
| `Observables.Sse.Reactive`（`SystemReactiveSseAdapter`） | 上面第一个 + System.Reactive | 仅 `Observables.Sse.Reactive` |

使用 `SseService` 或 R3 的 `SseObservable` 时导入 `using Observables.Sse;`。直接调用 System.Reactive 桥 `SystemReactiveSseAdapter` 时导入 `using Observables.Sse.Reactive;`。两个桥接项目复用中立运行时中的公开静态类 `SseProtocol`。

## 7. 启用连接选项

```csharp
var connection = new SseConnection(httpClient, endpoint, new SseConnectionOptions
{
    AutoReconnect = true,
    ShareConnection = true,
    RequestHeaders = new Dictionary<string, string> { ["X-Region"] = "east" },
});
```
