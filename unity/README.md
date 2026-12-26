# Unity 接入更多游戏

适用于 Android 横屏游戏。面板使用英文 UGUI，主推固定在左侧，右侧列表可滑动。页面内没有 WebView。打开时不会跳转到外部应用，玩家点击游戏卡片才会尝试启动游戏或商店。

![20 比 9 的 Unity 编辑器渲染结果](../docs/more-games/unity-1600.png)

[16∶9](../docs/more-games/unity-1280.png) · [19.5∶9](../docs/more-games/unity-1560.png) · [设计和故障示意图](../docs/more-games/README.md) · [在线目录](https://more.mo-mb.com/games.json)

## 接入

1. 复制本目录的 `Assets/MobGames` 和 `Assets/MobGames.meta` 到目标项目的 `Assets`，保留所有 meta。它是可直接复制的源码目录。当前验证环境为 Unity 6000.0.62f1，使用 UGUI、Unity Newtonsoft JSON 3.2.1 和内置 Image Conversion、UnityWebRequest、Android JNI 模块。运行测试还需要 Unity Test Framework。
2. 确认大厅有可用的 EventSystem 和输入模块。用 Button 和本地图标绑定下方入口。面板自行创建 Overlay Canvas，读取安全区。使用自定义 asmdef 时引用 `MobGames`。
3. Android 11+ 按需将推广包名合并进现有 AndroidManifest 的 `<queries>`，与 `<application>` 同级。可从仓库根目录运行下面的命令生成清单片段。将参数换成宿主包名。无需全量包查询权限。缺少可见性时仍可使用 GET，远端新增游戏不会自动获得可见性。

```sh
node -e "for(const a of require('./games.json').apps) if(a.id!==process.argv[1]) console.log('<package android:name='+JSON.stringify(a.id)+' />')" com.devgame66.csshot
```

下面的脚本挂到入口按钮，Inspector 的 On Click 绑定 `Open`。不同入口设置不同的 placement。宿主处理退出、设置等返回键之前应检查 `MoreGames.ConsumesBack`，关闭同帧也会返回 true。旧输入系统支持 Escape 和 JoystickButton1。只使用新输入系统时，宿主应在返回动作中调用 `MoreGames.Close()` 并消费该次输入。

```csharp
using MobGames;
using UnityEngine;

public sealed class CatalogButton : MonoBehaviour
{
    [SerializeField] string placement = "lobby";
    bool ownsPanel;

    void OnEnable() => MoreGames.Prepare();

    public void Open()
    {
        if (MoreGames.Show(placement, OnClosed))
            ownsPanel = true;
    }

    void OnDisable()
    {
        if (ownsPanel) MoreGames.Close();
    }

    void OnClosed() => ownsPanel = false;
}
```

## 实现与宿主分工

| 文件 | 行为 |
|---|---|
| [MoreGames.cs](Assets/MobGames/MoreGames.cs) | Prepare 读取内置文本，后台解析和读取磁盘。Show 防重复打开，打开后才联网。切场景或关闭时停止协程、释放请求和运行时纹理，回调一次 |
| [Catalog.cs](Assets/MobGames/Catalog.cs) | 校验协议、包名、版本、同源图标地址及摘要，过滤自身和停用项。按原顺序递补主推。写临时文件，替换成功后保留上版目录 |
| [MoreGamesView.cs](Assets/MobGames/MoreGamesView.cs) 和 [RoundedImage.cs](Assets/MobGames/RoundedImage.cs) | 按可用宽度显示 3 或 4 列。左侧、关闭按钮不随列表滚动。卡片可见至少一半时开始计曝光和加载图标 |
| [Store.cs](Assets/MobGames/Store.cs) | 仅使用已校验的包名。可启动时显示 OPEN，否则优先 Google Play 客户端，再尝试同包名的 HTTPS 页面。离线且不能启动时提示联网 |

Gun Strike 在大厅和退出页分别传入 `icon_UIRoot` 和 `icon_GameQuitPlane`。宿主负责本地图标、入口曝光与点击、退出页原生横幅的隐藏和恢复。卡片事件通过 `MoreGames.CardEvent` 回传事件名、入口和包名。每次打开每张卡最多记一次 `promo_impression`，点卡记 `promo_click`。在 Show 成功后订阅，关闭回调中退订。Gun Strike 在点卡时抑制下一次开屏广告。通用组件不依赖游戏的广告 SDK。

## 容错和更新

- 从 [Offline.json](Assets/MobGames/Resources/MobGames/Offline.json) 读取目录和 128 像素 JPG。缓存位于 `Application.persistentDataPath/MobGames`。主文件损坏会尝试 `games.json.bak`，再与内置快照比较版本。等待本地读取时可随时关闭。目录和图标均不可用时保留重试和关闭。
- [games.json](../games.json) 最多 64 KiB、64 款。只将更高版本的完整响应写入缓存。有可用目录时新内容下次打开生效。无本地数据时可临时显示有效行。坏图使用同包名内置图或名称首字母。图标按可见性串行获取，只接受同源、摘要匹配且不超过 12,000 字节的 128 × 128 渐进式 JPEG。
- 单次请求超时 5 秒，禁止重定向。同一进程中成功后 12 小时再检查。网络错误、429 和 5xx 最多自动重试两次，约 30 秒和 5 分钟，附少量随机延迟。支持秒数形式的 Retry-After。关闭后停止调度。手动重试有冷却。
- [运营构建步骤](../README.md) 生成网页、在线目录和离线文件。Unity 游戏发版时将本目录重新同步到游戏工程。线上改动不会改写已安装 APK 里的离线快照。回退需使用更高版本号。

## 验证

在 Unity Test Runner 的 EditMode 运行 [MobGames.Tests](Assets/MobGames/Tests/Editor)。预览测试需要图形设备，截图写到项目的 `Logs/MobImpl`。本页截图来自 Unity 测试相机，背景为测试底色。正式发布前在 Android 真机检查刘海区、返回键、原生横幅、滚动误触、安装与未安装、弱网、首次离线和多次开关后的内存占用。网页 iOS 映射仍由 build.js 维护，本组件只面向 Android。
