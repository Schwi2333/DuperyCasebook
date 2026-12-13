<h1 align="center">侦探杀 · 案卷</h1>

<p align="center">
  在《侦探杀：罪恶之城》里按 <kbd>H</kbd>，翻看这局的发言、换牌和连锁记录。
</p>

<p align="center">
  <strong><a href="https://github.com/Schwi2333/DuperyCasebook/releases/download/v1.0.0/DuperyCasebook-v1.0.0-windows.zip">下载 Windows 安装包</a></strong>　·　<a href="https://github.com/Schwi2333/DuperyCasebook/releases/latest">版本说明</a>　·　<a href="https://github.com/Schwi2333/DuperyCasebook/issues">反馈问题</a><br>
  <sub>非官方 Mod　／　Windows 10、11　／　Steam 1.0.17</sub>
</p>

![回看第 1 步，赌狗换了两张牌，「左抽」又换了一次左手牌](docs/images/pointer-replay-1600.png)

**刚换到的 ♦Q 怎么没了？** 调查赌狗时，左手的 ♣6 换成了 ♦Q，紧接着「左抽」又把它换成了 ♣3。点「回看」，两次换牌都能看到。

## 查记录

- **查原话**　鼠标放在角色上按 <kbd>H</kbd>，直接看他说过什么。案卷照录原话，真假得自己判断。
- **找一张牌**　按 <kbd>Ctrl</kbd> + <kbd>F</kbd> 搜 `梅花6` 或 `♣6`。也可以搜角色编号，比如 `#3`。
- **追连锁**　点「连锁」看谁触发了什么。左边的 `2 → 3` 表示第 2 项触发了第 3 项。
- **看当时的局面**　点「回看」，用 <kbd>←</kbd> <kbd>→</kbd> 前后翻。不会改变游戏进度。

<details>
<summary>实机截图 · 查发言、换牌和筹码收支</summary>

![按调查顺序查看角色发言和换牌记录](docs/images/pointer-journal-1600.png)

赌王发动技能前后都是 76 筹码。点开「连锁」才发现，中间加了两次 30，又扣了两次 30。

![赌王换牌后，「尊贵手牌」和「风险回报」相继触发](docs/images/balance-chain.png)

</details>

## 安装与卸载

1. 退出游戏，建议先备份存档。解压 [Windows 安装包](https://github.com/Schwi2333/DuperyCasebook/releases/download/v1.0.0/DuperyCasebook-v1.0.0-windows.zip)，双击 `DuperyCasebook.exe`。
2. 确认安装器找到的游戏目录，点「安装案卷」。如果没找到，点「浏览」选 `Dupery.exe`。
3. 进入案件，按 <kbd>H</kbd> 或点画面上方的「案卷」。

**卸载**时退出游戏，再打开安装器，点「卸载并恢复原版」。存档和案卷都会保留。

<a name="记录范围与兼容性"></a>
<details>
<summary>记录范围与兼容性</summary>

- 案卷从安装后开始记录。游戏还没揭晓的来源会显示「来源未明」。退出再读档后，有些记录可能查不到是谁触发的。
- 目前支持 Steam 1.0.17（Build 27293185）。游戏更新或其他 Mod 改过同一文件时，安装器可能会提示版本不符，请勿强行覆盖。
- 安装器未签名，需 .NET Framework 4.8。可用 [SHA256SUMS.txt](https://github.com/Schwi2333/DuperyCasebook/releases/download/v1.0.0/SHA256SUMS.txt) 校验下载的压缩包。

</details>

---

[存档与排错](docs/玩家说明.txt) · [开发与测试](docs/开发.md) · [MIT](LICENSE) · [第三方许可](THIRD-PARTY-NOTICES.txt)

<sub>代码使用 AI 辅助开发。游戏及截图中的美术归原权利人所有。</sub>
