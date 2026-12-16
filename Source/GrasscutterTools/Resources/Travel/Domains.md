# 秘境入口名称

四语入口名与关卡 ID 来自 [genshin-db 5.2.15](https://www.npmjs.com/package/genshin-db/v/5.2.15) 的 `src/min/data.min.json`。原始 [npm 包](https://registry.npmjs.org/genshin-db/-/genshin-db-5.2.15.tgz) 的 SHA-1 为 `93cbfc9483d202342300dd8fedf0b0605b01d965`。

按关卡编号合并简体中文、繁体中文、英文和俄文 `domains` 表的 `entranceName`，只保留本地四语 `Dungeon.txt` 均存在的非测试关卡。共 38 个入口、284 个关卡。另有 5 个冒险等阶突破候选来自本地关卡表，不根据编号猜测任务阶次。数据见 [DungeonNames.cs](../../Modern/DungeonNames.cs)，搜索在本地完成。

游戏名称与相关内容归其各自权利人所有。以下为[数据包附带的许可](https://unpkg.com/genshin-db@5.2.15/LICENSE)。

MIT License

Copyright (c) 2020 theBowja

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
