# v1.4.0-beta.114

## 简体中文

面向游戏 0.114.0 Beta（最低 0.114.0）；不能与正式版四件套混用。

### 玩法

- 新增第四批事件入侵：在 15 个原版事件中加入 20 条真盖塔专属路线，新增事件卡牌、遗物和药水，并改写部分既有入侵分支的剧情。
- 新增作弊指令，控制台输入：现在可不是计较物理法则的时候

### BUG修复

- 修复混合角色联机在「审判」的真盖塔路线挑战三骑士时卡住的问题，并修正「多尼斯异鸟巢」真盖塔路线的开战同步。
- 购买良好市民证仍需付费，但不再消耗本幕的零元购资格。
- 修复获得菲涅耳透镜后，部分新获得、符合条件且直接提供格挡的真盖塔技能牌没有获得「灵巧」附魔的问题。
- 修复RitsuLib的兼容性问题

### QoL / 平衡性

- 加快「变形攻击」的连段演出；精神指令牌在原有类型栏中显示气力图标和所需数值。
- 新增可选 BGM《皇帝的碎片》；持有良好市民证时，商人会根据本幕免费资格是否已用改变招呼，零元购成交也有专属反应。
- 「天选之子」每次变形获得的格挡降低；气力不变。
- 「备用武藏克隆」重做为「武藏的帽子」
- 「圣龙咆哮」新增「永恒」，基础伤害提高；盖塔曼陀罗奖励的这张牌不再自带「腐化」。

## English

Targets game 0.114.0 Beta (minimum 0.114.0). Do not mix these files with the stable package.

### Gameplay

- Added the fourth wave of Event Invasions: 20 Shin Getter routes across 15 base-game events, with new event cards, relics, and a potion. Rewrote parts of existing invasion routes.
- Added a cheat command. Enter this phrase in the console: Now is not the time to worry about the laws of physics

### Bug Fixes

- Fixed a mixed-character multiplayer stall when challenging the three knights on Shin Getter's route in The Trial, and fixed combat-start synchronization on Shin Getter's route in Byrdonis Nest.
- Buying the Good Citizen Card still costs gold and no longer uses up that act's free purchase.
- Fixed some eligible Shin Getter skills that directly grant Block not gaining Nimble when acquired after Fresnel Lens.
- Fixed a compatibility issue with RitsuLib.

### QoL / Balance

- Sped up Change Attack's transformation sequence. Spirit Commands now show the Ki icon and required amount alongside their existing card type.
- Added “Fragment of the Emperor” as a selectable BGM track. The merchant now greets Good Citizen Card holders based on whether that act's free purchase is still available and reacts differently when it is used.
- Chosen One grants less Block per transformation. Ki gain is unchanged.
- Reworked Spare Musashi Clone into Musashi's Hat.
- Saint Dragon Roar now has Eternal and deals more base damage. The copy obtained from Getter Mandala no longer comes with Corrupted.

## 日本語

ゲーム 0.114.0 Beta（最低 0.114.0）向け。正式版のファイルと混在させないでください。

### ゲームプレイ

- 第4弾のイベント侵入を追加。本編イベント15件に真ゲッター専用の分岐20本を加え、イベントカード、レリック、ポーションを追加しました。既存の侵入分岐のシナリオも一部改稿。
- チートコマンドを追加。コンソールに入力：物理法則もあったもんじゃねえな

### 不具合修正

- 異なるキャラクターで組んだマルチプレイで、「裁判」の真ゲッター分岐から三騎士戦に進めなくなる不具合を修正。「ビャードニスの巣」の真ゲッター分岐で戦闘を開始する際の同期も修正しました。
- 良き市民証の購入には引き続きゴールドが必要ですが、その購入で同じ章の無料購入枠を消費しなくなりました。
- フレネルレンズ入手後に新たに入手した、ブロックを直接得る一部の対象となる真ゲッターのスキルに「身軽」が付かない不具合を修正。
- RitsuLib との互換性の問題を修正しました。

### QoL / バランス

- 「チェンジアタック」の連続変形演出を高速化。精神コマンドカードは、既存のカードタイプ欄に気力アイコンと必要量を表示します。
- 選択可能な BGM に「皇帝の欠片」を追加。良き市民証を持っていると、無料購入枠の使用状況に応じて商人の挨拶が変わり、無料購入の成立時にも専用の反応が出ます。
- 「選ばれし者」で変形時に得るブロックを減少。気力の獲得量は変更ありません。
- 「予備の武蔵クローン」を「武蔵の帽子」にリニューアル。
- 「聖龍咆哮」に「永劫」を追加し、基本ダメージを引き上げました。ゲッターマンダラで入手する「聖龍咆哮」には「蝕み」が付かなくなりました。

## Package Contract

- Target: game `0.114.0 Beta`; manifest version `v1.4.0-beta.114`, minimum game version `0.114.0`.
- Beta source tag: `mod-v1.4.0-beta.114-hotfix.1`.
- Beta archive: `shin-getter-mod-v1.4.0-beta.114.zip`.
- Archive root: `ShinGetterMod.dll`, `ShinGetterMod.pck`, `ShinGetterMod.json`, `mod_image.png`.
- [Download the 114 Beta archive](https://github.com/AiurArtanis/sts2-shin-getter-mod/releases/download/mod-v1.4.0/shin-getter-mod-v1.4.0-beta.114.zip) from the v1.4.0 Release.

## 114 Beta

- 适配 0.114.0 Beta：修正斗志反杀后的伤害结算，且伤害预览不再消耗不屈、活化蓝宝石和武藏的帽子效果。
- 0.114.0 Beta compatibility: fixed damage resolution when Fighting Spirit kills the attacker. Damage previews no longer spend Indomitable, Activated Sapphire, or Musashi's Hat.
- 0.114.0 Beta に対応。闘志の反撃で攻撃者を倒した際のダメージ処理と、プレビューで不屈・活性化サファイア・武蔵の帽子の効果が消費される問題を修正。
