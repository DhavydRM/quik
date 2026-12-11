# QUIK (`QuickTV`)

**Captura Inteligente e Auto-Conexão para Suporte Remoto** — utilitário desktop leve para Windows 10/11 que captura ID e senha diretamente de qualquer região da tela via OCR nativo (offline) e inicia automaticamente a conexão no **TeamViewer** ou **AnyDesk**.

---

## Principais Recursos

- **Captura de tela congelada e DPI-aware (`PerMonitorV2`):** cobre todos os monitores em pixels físicos reais (sem distorção em escalas 125%–200% do Windows 11) e congela a tela antes de exibir o overlay, evitando interferência do DWM na leitura.
- **OCR 100% offline (`Windows.Media.Ocr`):** usa o motor nativo do Windows com pré-processamento adaptativo (margem branca de 28px, reescala bicúbica 2x/3x e até 3 passagens com detecção/inversão automática para **Dark Mode**).
- **Parser inteligente de credenciais:** reconhece rótulos em português e inglês do TeamViewer e AnyDesk, preserva quebras de linha do OCR e sanitiza ambiguidades visuais comuns (`O` → `0`, `I`/`l`/`|` → `1`).
- **Atalhos globais confiáveis no Windows 11:** registro via `RegisterHotKey` em janela Win32 dedicada (`NativeWindow`) com fallback automático via Low-Level Keyboard Hook (`WH_KEYBOARD_LL`) e proteção contra instâncias duplicadas (`Mutex`).
- **Bandeja do sistema (`System Tray`):** roda discretamente em segundo plano com menu rápido, notificações de status e opção de ativar/desativar a conexão automática.

---

## Atalhos e Cores Visuais

Cada ferramenta possui atalhos dedicados e cor própria no retângulo de seleção para confirmação visual imediata:

| Aplicativo | Atalhos Globais | Cor da Seleção | Comportamento |
|---|---|---|---|
| **TeamViewer** | `Alt + Q`, `F8` ou `Ctrl + Shift + Q` | Azul (`#0E8EE9`) | Extrai ID + Senha, copia para o clipboard e abre `TeamViewer.exe -i <id> -p "<senha>"` |
| **AnyDesk** | `Alt + A`, `F9` ou `Ctrl + Shift + A` | Vermelho (`#EF443B`) | Extrai ID (9–10 dígitos), copia para o clipboard e abre `AnyDesk.exe <id>` |
| **Cancelar captura** | `ESC` ou **Clique direito** | — | Fecha o overlay sem copiar ou conectar |

---

## Instalação e Atualização (Usuário Final)

1. Baixe o `Instalador_QUIK_Setup.exe` na aba **Releases** do repositório.
2. Execute o instalador normalmente (não exige privilégios de administrador — instala em `%LocalAppData%\Programs\QUIK`).
3. **Atualização por cima da versão atual:** o instalador pode ser executado diretamente sobre uma instalação existente; ele encerra instâncias ativas (`QuickTV.exe`/`QUIK.exe`), limpa binários/atalhos/serviços legados e mantém o diretório e preferências anteriores.

### Recomendação para uso com AnyDesk
Recomenda-se **instalar o AnyDesk** na máquina para que o QUIK consiga abri-lo automaticamente mesmo quando estiver fechado. Além de processos já abertos e pastas padrão de instalação (`Program Files`, `AppData` e Registro), o QUIK também procura executáveis portáteis em:
- `Downloads` (`AnyDesk.exe` ou `AnyDesk*.exe`)
- `Área de Trabalho` (`AnyDesk.exe` ou `AnyDesk*.exe`)
- `C:\LC sistemas - Softhouse` (`AnyDesk.exe` ou `AnyDesk*.exe`)

---

## Fluxo de Funcionamento

```mermaid
flowchart LR
    A["Atalho Global / Bandeja"] --> B["SnippingWindow (Tela Congelada)"]
    B --> C["Recorte em Pixels Físicos (DPI)"]
    C --> D["WindowsOcrService (Até 3 passagens + Dark Mode)"]
    D --> E["CredentialParser (ID / Senha)"]
    E --> F["Clipboard (com retry)"]
    F --> G{"Destino"}
    G -- "TeamViewer" --> H["TeamViewer.exe -i ID -p SENHA"]
    G -- "AnyDesk" --> I["AnyDesk.exe ID"]
```

---

## Stack Tecnológica

| Camada | Tecnologia |
|---|---|
| **Runtime & Linguagem** | C# / `.NET 8` (`net8.0-windows10.0.19041.0`, `x64`) |
| **Interface Desktop** | WPF (`SnippingWindow`, janela host) + Windows Forms (`NotifyIcon`, `NativeWindow`) |
| **OCR Local** | WinRT `Windows.Media.Ocr.OcrEngine` |
| **Captura & Interop** | `System.Drawing` (GDI+) + Win32 P/Invoke (`user32.dll`, `gdi32.dll`, `kernel32.dll`) |
| **Instalador** | Inno Setup 6 (`ISCC.exe`) + PowerShell (`build_installer.ps1`) |

### Estrutura do Projeto

```text
QUIK/
├── QuickTV.csproj                # Projeto .NET 8 WPF + WinForms + WinRT SDK
├── app.manifest                  # DPI PerMonitorV2, compatibilidade Win10/11 e longPathAware
├── app_icon.ico                  # Ícone do app, bandeja e instalador
├── App.xaml / App.xaml.cs        # Entry point, Mutex de instância única e logs em %LocalAppData%\QUIK
├── MainWindow.xaml / .xaml.cs    # Janela host oculta, NotifyIcon, atalhos e fluxo principal
├── Models/
│   ├── RemoteAppTarget.cs        # Destino da captura (TeamViewer | AnyDesk)
│   └── RemoteCredentials.cs      # Modelo de credenciais extraídas (Id, Password, RawText)
├── Views/
│   └── SnippingWindow.xaml / .cs # Overlay congelado em tela cheia com seleção azul/vermelha
├── Services/
│   ├── HotkeyManager.cs          # RegisterHotKey (NativeWindow) + fallback WH_KEYBOARD_LL
│   ├── WindowsOcrService.cs      # Pré-processamento, Dark Mode e OCR multi-passagem
│   ├── CredentialParser.cs       # Regexes PT/EN + sanitização de erros de OCR
│   ├── TeamViewerService.cs      # Descoberta e conexão CLI com TeamViewer
│   └── AnyDeskService.cs         # Descoberta (instalado/portátil/LC sistemas) e conexão CLI com AnyDesk
├── installer/
│   ├── QUIK_Setup.iss            # Script Inno Setup com atualização limpa
│   ├── WizardImage0.png          # Arte lateral do instalador
│   └── WizardSmallImage0.png     # Arte superior do instalador
└── build_installer.ps1           # Publicação win-x64 single-file + compilação do instalador
```

---

## Como Compilar e Gerar o Instalador

### Pré-requisitos
- Windows 10 ou Windows 11 (`x64`)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Pacote de idioma com OCR instalado no Windows (`pt-BR` ou `en-US`)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) *(apenas para compilar o instalador)*

### Comandos

**Compilar o projeto (Release):**
```powershell
dotnet build QuickTV.csproj -c Release
```

**Publicar (`win-x64` self-contained single-file) e gerar `Instalador_QUIK_Setup.exe`:**
```powershell
powershell -ExecutionPolicy Bypass -File .\build_installer.ps1
```

---

## Logs e Solução de Problemas

- **Arquivos de log:** erros operacionais e exceções não tratadas são gravados em:
  - `%LocalAppData%\QUIK\quicktv_error.log`
  - `%LocalAppData%\QUIK\quicktv_crash.log`
- **Aviso "OCR indisponível":** verifique em *Configurações do Windows → Hora e idioma → Idioma e região* se o idioma instalado possui o recurso de **Reconhecimento óptico de caracteres (OCR)** baixado.
- **Janelas abertas como Administrador (UIPI):** se um atalho estiver usando o fallback `WH_KEYBOARD_LL` e o foco estiver em uma janela elevada, o Windows pode bloquear a captura da tecla para processos não elevados. Use o atalho primário (`RegisterHotKey`) ou dispare a captura pelo ícone na bandeja.

---

## Autor

Desenvolvido por **Dhavyd Romano** ([@DhavydRM](https://github.com/DhavydRM)).
