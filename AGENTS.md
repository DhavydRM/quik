---
description: Regras permanentes de desenvolvimento, documentação, versionamento e build do projeto QUIK (QuickTV).
---

# Regras do Projeto QUIK (`QuickTV`)

## 1. Documentação de Código e Regras de Negócio
- Em **todas as novas features, correções e refatorações** em C#:
  - Comentar **funções/métodos** com uma frase curta e simples explicando o que fazem, sem jargão técnico excessivo.
  - Comentar **todos os blocos lógicos relevantes** (eventos/lambdas, inicializações, chamadas Win32/SO, montagem de UI/menu, validações, blocos `if` e laços `foreach`) de forma resumida e direta, permitindo abrir qualquer arquivo e entender rapidamente o que cada trecho faz para facilitar a manutenção manual.

## 2. Geração do Instalador (`Instalador_QUIK_Setup.exe`)
- **Regra obrigatória de ordem:** **só gerar o instalador após a conclusão do commit** — nunca executar `build_installer.ps1` antes de commitar as alterações.
- Após concluir commits com alterações funcionais no aplicativo, executar:
  ```powershell
  powershell -ExecutionPolicy Bypass -File .\build_installer.ps1
  ```
- Em commits exclusivamente de documentação (ex.: `README.md`, comentários XML ou este arquivo), não é necessário regerar o instalador, salvo pedido explícito.
- O arquivo `Instalador_QUIK_Setup.exe` **não** deve ser versionado no Git (permanece no `.gitignore` e é distribuído via GitHub Releases).

## 3. Versionamento (Git)
- Utilizar **Conventional Commits** (`feat:`, `fix:`, `docs:`, `build:`, `refactor:`, `test:`, `chore:`) em português, deixando explícitos os bugs resolvidos e novas implementações.
- Nunca executar `git push` sem confirmação explícita do usuário.

## 4. Invariantes Técnicos do QUIK (Windows 11)
- **Captura de tela (`Views/SnippingWindow.xaml.cs`):** preservar o congelamento prévio da tela virtual em pixels físicos (`GetSystemMetrics` + conversão `PointToScreen`) para garantir precisão em DPI `PerMonitorV2` e evitar race condition do DWM.
- **Atalhos globais (`Services/HotkeyManager.cs`):** manter janela Win32 dedicada (`NativeWindow`) com fallback `WH_KEYBOARD_LL` disparando callbacks no `ThreadPool`.
- **AnyDesk (`Services/AnyDeskService.cs`):** manter a busca no diretório `C:\LC sistemas - Softhouse` além de processo ativo, instalação padrão, Registro e portáteis em `Downloads`/`Desktop`.
- **Logs (`App.xaml.cs`):** gravar sempre em `%LocalAppData%\QUIK\`, nunca no diretório de trabalho atual.
