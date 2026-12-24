<div align="center">

<img src="assets/icon.png" width="110" alt="ModKitty">

# ModKitty 以撒助手

《以撒的结合：忏悔+》专用的道具说明和攻略浮窗

打开游戏时自动出现，关闭游戏时自动停止

### [⬇ 下载 ModKitty](../../releases/latest/download/ModKitty.zip)　　[⬇ 只下载以撒助手](../../releases/download/isaac-guide-1.12.2/isaac-guide-1.12.2.zip)

第一次用：下载 ModKitty，里面已经带了以撒助手<br>已经有 ModKitty：只下载以撒助手，再导入

Windows 10 / 11

</div>

## 开始使用

1. [下载 ModKitty](../../releases/latest/download/ModKitty.zip) 并解压。
2. 双击 **ModKitty**，任务栏右侧出现猫咪就好了。不用安装。
3. 打开以撒，浮窗会自动出现。第一次用时，再重启一次游戏，实时数据才会显示。
4. 想开机自动启动：双击猫咪，勾选「开机自动启动」。

> Windows 弹出安全警告时，点「更多信息 → 仍要运行」。原因是没有数字签名，代码全部公开。

已经有 ModKitty 的话，下载[以撒助手](../../releases/download/isaac-guide-1.12.2/isaac-guide-1.12.2.zip)后不用解压，直接把 zip 拖进 mod 列表。

双击猫咪打开 mod 列表，可以开关、导入和删除 mod，修改选项。

<img src="images/list.png" width="640" alt="mod 列表">

## 功能

<img src="images/items.png" width="390" alt="道具页"> <img src="images/small.png" width="390" alt="缩小后">

- **道具**：房间里和身上道具的中文说明、品质、充能、变身进度。
- **路线**：各结局的下一步。
- **成就**：每个角色还没解锁的成就和条件。
- **工具**：按中文或英文名搜索道具。控制台（作弊）默认收起。
- **联机**：不开 mod 也能用，看屏幕认出眼前的道具。

| 操作 | |
|---|---|
| `F9` | 显示或隐藏 |
| `F10` | 放开鼠标，再按一次回到游戏 |
| 右上角 `－` | 缩小，只留眼前的道具 |
| 标题栏「样式」 | 换主题、字体、大小、透明度、文字阴影 |

### 需要

- Steam 版《以撒的结合：忏悔+》
- 创意工坊的 [External Item Descriptions](https://steamcommunity.com/sharedfiles/filedetails/?id=836319872)，道具说明来自它。没有订阅时浮窗会提醒。

### 联机

联机要关掉所有 mod，读不到游戏数据，所以改成看屏幕：

1. 每两秒截取一次游戏画面。
2. 用 900 多个道具图标逐个比对颜色和形状，相似度到 92% 才显示。
3. 从 External Item Descriptions 里取出对应的说明。

全部在本机计算，不联网，截图用完就丢。不读游戏内存，也不改存档。

光线太暗、道具被挡住或图标太像时，可能认错或认不出。塔罗牌、普通卡牌、符文和胶囊外形相同，认不出是哪一个。

## 注意

- 以撒助手会在游戏的 `mods` 文件夹里放两个小 mod：`modkitty-overlay` 和 `modkitty-commands`，用来读取数据和执行控制台指令。
- 删除：先取消「开机自动启动」并退出，再删掉 ModKitty 文件夹和上面两个小 mod。
- mod 是会在电脑上运行的程序，只导入信任的来源。
- ModKitty 启动时联网检查 ModKitty 和 mod 的新版本，更新前会先询问，可在 mod 列表里关闭。不收集数据。
- 有问题请到 [Issues](../../issues) 反馈，附上日志（mod 列表 → 打开日志）。日志可能含有 Windows 用户名，发送前请检查。

## 编译

只想用的话，请点上面的下载按钮。仓库和 Source code 压缩包里只有源码，没有程序。

编译用 Windows 自带的编译器，不用装别的：运行 `build.ps1` 得到 `ModKitty.exe`，运行 `mods\isaac-guide\source\build.ps1` 得到以撒助手。

---

成就条件参考 [wiki.gg](https://bindingofisaacrebirth.wiki.gg) 整理。玩家自制，和游戏官方无关。

[MIT License](LICENSE)
