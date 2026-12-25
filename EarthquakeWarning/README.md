# 🌍 ClassIsland 地震预警插件

![Banner](https://raw.githubusercontent.com/denglihong2007/MyPhotoBed/refs/heads/master/e695f20f-2474-41ce-be05-4957873ee48b.png)

一个为 **ClassIsland** 量身定制的实时地震预警 (EEW) 扩展插件。

---

## 🚀 快速上手

### 1. 安装插件
* 下载最新的插件发行包。

### 2. 关键设置（必读！）
> [!CAUTION]
> **安装后，插件默认可能不会立即生效。为了确保您能收到预警，请务必执行以下操作：**
> 
> 1. 打开 ClassIsland **设置**。
> 2. 导航至 **[提醒]** 设置页。
> 3. 在 **[提醒提供方]** 栏目中选择 **[地震预警]** ，配置您的**地理位置信息**、**预警阈值**以及**通知策略**。
> 4. 建议点击“预警演练”以确保弹窗正常工作。

---

## ✨ 功能特性

* **实时监测**：接入可靠数据源，秒级同步地震预警信息。
* **省流量**：获取数据时启用 gzip 压缩，空闲时按设定间隔轮询，地震进行中自动切回秒级同步；也可在设置中调整间隔或完全关闭后台获取。
* **跨平台**：目标框架为 net8.0，可在 Windows、macOS 和 Linux 上运行。
* **现代 UI**：基于 FluentAvalonia 开发，融入 Fluent 设计语言。
* **自动倒计时播报**：内置预渲染倒计时音频，三平台一致；可单独开关并设置播报阈值；最后 10 秒连续播报倒计时，Windows 下播放提示音和倒计时期间自动提高系统音量，无需手动配置音效。
* **高度自定义**：支持自定义本地烈度阈值、地理位置等。

![Preview](https://raw.githubusercontent.com/denglihong2007/MyPhotoBed/refs/heads/master/a22e6600-8252-4f6c-9809-ea00c366c4ce.png)

---

## ⚠️ 免责声明

* **非预测工具**：本插件仅分发地震预警信息，并非地震预测。
* **不保证时效**：地震预警信息通过小米 MIUI 地震预警服务提供。受网络延迟、服务器状态等不可控因素影响，预警信息可能存在延迟或误差。
* **法律责任**：作者对因信息延迟、误报或漏报所造成的任何损失不承担法律责任。请以官方发布的防震减灾信息为准。

---

## 🤝 致谢与版权

* **代码授权**：本项目部分代码参考了 [kengwang/EarthQuakeWarning](https://github.com/kengwang/EarthQuakeWarning)，已获得相关授权。
* **贡献者**：[ZRL4142142](https://github.com/ZRL4142142)：预警提示音、提示内容滚动显示与打断提醒的原始实现
* **UI 框架**：[FluentAvalonia](https://github.com/amwx/FluentAvalonia)
* **插件作者**：电排骨 (QQ: 2639367181)

---
