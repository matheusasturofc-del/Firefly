<p align="center"><img src="docs/icon.png" width="80" alt=""></p>

# Firefly

Gerenciador de mods para Hollow Knight (Windows, macOS e Linux). Suporte a Silksong está planejado.

![Firefly](docs/screenshots/mods.png)

Usa a mesma lista de mods da comunidade que o Scarab e o Lumafly ([hk-modding/modlinks](https://github.com/hk-modding/modlinks)) e a mesma estrutura de pastas, então mods instalados por eles aparecem aqui.

## O que faz

- Lista, busca e filtra os mods da comunidade por categoria.
- Instala, atualiza e remove mods, resolvendo dependências.
- Confere o SHA256 de cada download.
- Ativa e desativa mods sem desinstalar.
- Atualizar um mod mantém arquivos que você adicionou na pasta dele (por exemplo, skins do Custom Knight).
- Instala a Modding API, guarda uma cópia do jogo original e permite jogar sem mods.
- Lê a versão do jogo e avisa quando ela não é compatível com a Modding API.
- Faz backup e restauração dos saves.
- Perfis de mods, com exportação e importação em `.json`.
- Instala mods e builds de teste da API a partir de arquivos locais.
- Abre links `firefly://` e `scarab://`.
- Encontra o jogo na Steam, GOG e Xbox.
- Tema escuro ou claro, com cor de destaque. Interface em português e inglês.

## Versão do jogo

A Modding API atual funciona com o Hollow Knight **1.5.78.11833**. A versão mais recente do jogo (1.5.12459 e posteriores) ainda não é suportada pela API, então nenhum mod carrega nela. Na Steam, volte para a versão compatível em *Propriedades → Betas → 1.5.78.11833*. Faça um backup dos saves antes (Configurações → Saves).

Se sair um build de teste da API para a versão nova, instale pelo Firefly em *Configurações → Avançado → Instalar API de arquivo*.

## Instalar

Baixe o `.zip` do seu sistema em Releases (ou em Actions → Build → Artifacts), extraia e abra o `Firefly`.

## Compilar

Requer o [.NET 8 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project src/Firefly
```

```bash
dotnet test
```

```bash
dotnet publish src/Firefly -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

`FIREFLY_SCREENSHOTS=<pasta>` salva capturas de cada tela durante os testes. `FIREFLY_NETWORK_TESTS=1` ativa um teste que baixa a lista real e instala a API e um mod.

## Arquivos

- Mods: `<jogo>/hollow_knight_Data/Managed/Mods/<Mod>`. Desativados ficam em `Mods/Disabled/<Mod>`.
- Configurações, perfis e backups de saves: `%APPDATA%\Firefly` (Windows), `~/.config/Firefly` (Linux), `~/Library/Application Support/Firefly` (macOS).

---

Projeto de fãs, sem vínculo com a Team Cherry. Hollow Knight e Silksong são marcas da Team Cherry.
