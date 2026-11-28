<p align="center"><img src="docs/icon.png" width="96" alt="Firefly"></p>

<h1 align="center">Firefly</h1>
<p align="center"><b>Central de mods para Hollow Knight</b> · <i>Hollow Knight mod hub</i><br>
Silksong: em breve / coming soon</p>

![Firefly](docs/screenshots/mods.png)

> 🇧🇷 Português abaixo · 🇺🇸 [English below](#english)

## Português

Firefly é um gerenciador de mods para Hollow Knight, feito por fãs, com um painel inspirado no visual do jogo. Funciona como o Scarab e o Lumafly e usa a mesma lista de mods da comunidade ([hk-modding/modlinks](https://github.com/hk-modding/modlinks)), então os mods que você já instalou com eles aparecem aqui automaticamente.

### Funcionalidades

- **Mais de 700 mods** da lista oficial da comunidade, com busca por nome, autor, descrição ou tag, filtro por categoria e ordenação.
- **Instalar, atualizar e remover** com um clique. As **dependências** são instaladas sozinhas, e o Firefly avisa antes de você remover algo de que outro mod precisa.
- **Verificação SHA256** de todo download. Um arquivo corrompido nunca substitui o mod que já está instalado.
- **Ativar/desativar** mods sem desinstalar, além de botões para ativar ou desativar todos de uma vez.
- **Atualizar tudo** em um clique, com contador de atualizações na barra lateral.
- **Modding API**: instala e atualiza a API, faz backup do jogo original e alterna entre **jogar com mods** e **jogar vanilla**.
- **Perfis/modpacks**: salve conjuntos de mods, troque entre eles e exporte/importe como `.json` para compartilhar.
- **Instalar de arquivo** (`.dll` ou `.zip`) para mods que não estão na lista.
- **Links de 1 clique**: `firefly://download/NomeDoMod` e os links `scarab://` usados nas páginas de mods da comunidade.
- **Detecção automática do jogo** (Steam com várias bibliotecas, GOG e Xbox/Game Pass) no Windows, macOS e Linux.
- **7 temas**: Alma, Abismo, Infecção, Trupe Grimm, Caminho Verde, Pico de Cristal e Palácio Branco, com partículas de "alma" animadas (dá para desligar).
- **Português e inglês**, com troca de idioma na hora.
- **Modo offline**: usa a última lista baixada e tenta mirrors automaticamente (GitHub e jsDelivr). Também aceita uma URL de ModLinks personalizada.
- Botão **Jogar** (abre pela Steam quando o jogo está numa biblioteca Steam).

| Tema Trupe Grimm | Configurações |
|---|---|
| ![](docs/screenshots/grimm.png) | ![](docs/screenshots/settings.png) |

### Como usar

1. Baixe o `.zip` do seu sistema na aba **Releases** (ou em **Actions → Build → Artifacts**) e extraia.
2. Abra o `Firefly`. Se o jogo não for encontrado sozinho, clique em **Escolher pasta…** e selecione a pasta do Hollow Knight.
3. Instale a **Modding API** (o Firefly oferece isso no primeiro mod que você instalar) e escolha seus mods.
4. Clique em **Jogar**.

### Compilar

Requer o [.NET 8 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project src/Firefly
```

```bash
dotnet test
```

Para gerar um executável único (troque `win-x64` por `linux-x64`, `osx-x64` ou `osx-arm64`):

```bash
dotnet publish src/Firefly -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Variáveis úteis nos testes: `FIREFLY_SCREENSHOTS=pasta` salva capturas de tela de cada página, e `FIREFLY_NETWORK_TESTS=1` roda um teste real que baixa a lista, instala a API e um mod.

### Estrutura

```
src/Firefly/
  Services/      ModLinks (download + parser), instalador, detecção do jogo, perfis, temas, links firefly://
  ViewModels/    lógica da interface (MVVM, CommunityToolkit.Mvvm)
  Views/         janela principal (Avalonia XAML)
  Themes/        estilos e ícones
  Localization/  textos PT/EN
  Controls/      partículas animadas
tests/Firefly.Tests/   testes de unidade, instalador e interface (Avalonia headless)
```

Onde ficam os arquivos:
- **Mods**: `<jogo>/hollow_knight_Data/Managed/Mods/<Mod>`. Mods desativados vão para `Mods/Disabled/<Mod>`, o mesmo formato do Scarab e do Lumafly.
- **Configurações e perfis**: `%APPDATA%/Firefly` (Windows), `~/.config/Firefly` (Linux) ou `~/Library/Application Support/Firefly` (macOS).

---

## English

Firefly is a fan-made Hollow Knight mod manager with a panel inspired by the game's look. It works like Scarab and Lumafly and uses the same community mod list ([hk-modding/modlinks](https://github.com/hk-modding/modlinks)), so mods you already installed with those tools show up here automatically.

**Features:** search and filter 700+ mods; one-click install/update/uninstall with automatic dependency resolution; SHA256 verification of every download; enable/disable mods without uninstalling; update all; Modding API install with a vanilla backup and a "play vanilla" toggle; profiles/modpacks with JSON export and import; install from a local `.dll` or `.zip`; `firefly://` and `scarab://` one-click links; automatic game detection (Steam, GOG, Xbox) on Windows, macOS and Linux; 7 themes with animated soul particles; Portuguese and English UI; offline cache with mirror fallback.

**Build:** `dotnet run --project src/Firefly` · **Test:** `dotnet test`

---

Firefly is a fan project and is not affiliated with Team Cherry. *Hollow Knight* and *Silksong* are trademarks of Team Cherry. The display font is [Cinzel](https://github.com/NDISCOVER/Cinzel) (SIL Open Font License, see `src/Firefly/Assets/Fonts/OFL.txt`). All icons and the emblem are original.
