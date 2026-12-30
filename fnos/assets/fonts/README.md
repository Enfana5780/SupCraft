# 内置字体

- `NotoSansCJKsc-Regular.otf`：Noto Sans CJK SC Regular，SIL Open Font License 1.1。
- SHA256：`2c76254f6fc379fddfce0a7e84fb5385bb135d3e399294f6eeb6680d0365b74b`

目前 POC 只内置 Regular，粗体由 libass 合成。若需要原生 Bold，可把 `NotoSansCJKsc-Bold.otf` 放进本目录，构建脚本会一起复制；文件名不要改。

来源：<https://github.com/notofonts/noto-cjk/tree/main/Sans/OTF/SimplifiedChinese>

不要放入微软雅黑、宋体等不可再分发的商业字体。字体只作为缺失字体兜底，不覆盖用户在字体目录中提供的同名字体。
