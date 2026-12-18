# 祈愿阵容来源

[WishHistory.json](WishHistory.json) 收录 4.7 上半至 7.3 上半的 45 期普通活动祈愿，每期两组角色祈愿和一组武器祈愿，共 135 组。7.3 上半按 2026 年 12 月 16 日开启的公告收录。集录祈愿、特殊活动和未公布完整阵容的期次不在此表中。

每项只记录版本期次 `phase`、活动类型 `gachaType` 和两个星级的概率提升名单。301 和 400 对应两组角色，302 对应武器。角色采用服务器的卡片编号，武器采用物品编号。原始公告编号仅用来查证来源。时间、保底、价格、常驻池和服务器排期由用户的卡池文件决定。

数据来源包括[Yatta 活动日历](https://gi.yatta.moe/assets/data/event.json)、[安娜丝塔夏](https://genshin.hoyoverse.com/en/news/detail/22037)、[达妮卡](https://genshin.hoyoverse.com/en/news/detail/22038)、[神铸赋形](https://genshin.hoyoverse.com/en/news/detail/22043)、[GachaPoint 角色记录](https://github.com/GachaPoint/GachaPoint-Data/blob/fccf04ebfb13336d4afcc2b5eca92cf270cda38b/banners_schedule.json)、[武器记录](https://github.com/GachaPoint/GachaPoint-Data/blob/fccf04ebfb13336d4afcc2b5eca92cf270cda38b/weapon_banners.json)、[Altermoe 的期次数据](https://github.com/Altermoe/dsh-gacha-hub/blob/9184f7ed52dd1ea3baecbbc2ca0d8435053678cc/assets/banners/genshin.json)、[Samsara 记录](https://github.com/benlei/samsara-web/blob/b242933d27e9adff071c1d63eedbb84711d0038e/public/data/banners.yaml)、[KeyPJ 记录](https://github.com/KeyPJ/FetchData/blob/37afa9c5212e5a6d5f7fc56f14e6e2e8de678985/data/gacha/gi/character.json)、[Zhaokugua/Grasscutter_Banners](https://github.com/Zhaokugua/Grasscutter_Banners/tree/d80eff93c42c7ec7aa38db891a2c55ca8d4b941b)。

以上仅整理祈愿期次、游戏编号和资源名称，未收录公告正文或卡面图片。游戏相关名称及内容归其各自权利人所有。

## 重新生成

在仓库根目录下用 Python 3.9 或以上版本执行[脚本](../../../../Tools/build_wish_history.py)。首次运行下载三个固定版本的公开 JSON 到 `Source/GrasscutterTools/obj/WishHistory` 并检查 SHA-256。用 `--cache` 可指定已下载的文件目录。

```text
python -X utf8 Tools/build_wish_history.py
python -X utf8 Tools/build_wish_history.py --check
```

`--events event.json` 可额外读取保存的 Yatta 日历并逐条核对名单。使用 `--events live` 会请求当前日历，历史公告已全部轮换时会提示无可核对项目。增加新版本前应确认完整名单、两组角色顺序和对应客户端的资源名。
