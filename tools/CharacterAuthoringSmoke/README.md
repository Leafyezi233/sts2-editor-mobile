# 自建角色离线验收

```sh
dotnet run --project tools/CharacterAuthoringSmoke/CharacterAuthoringSmoke.csproj
```

用纯 C# 构造包内自建角色、修改资料并写读临时 JSON；检查开局引用与卡池归属的区别、引用错误定位和数量校验。随后用合成模板检查真实导出器：改名不会更换角色、专属卡池或遗物的生成类型，同一局部 ID 在不同包下仍生成不同类型。

这不是游戏运行验收：不加载 Godot、不启动游戏、不接触任何游戏存档。生成类型只是导出结构检查，不代表原版角色被修改，也不代表已验证自建角色可开局、战斗或读档。
