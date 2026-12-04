# Relatório de Auditoria de Segurança — MiniWin 0.19

**Data**: 2026-12-03
**Escopo**: `ClaudeIA\projetos\MiniWin` — código C# (src/*.cs), csproj, app.manifest, build.bat, binários em `dist/`, novos assets do logo.
**Modo**: Read-only (só o logo/ícone foi alterado, a pedido)
**Ferramentas usadas**: grep de padrões de secrets, `strings` nos .exe, revisão manual
**Limitações**: sem histórico Git (pasta não é repositório); sem .NET SDK no ambiente de análise, então a v0.19 não foi compilada/testada aqui; sem análise dinâmica no Windows.

## Scorecard Executivo

| Categoria                  | Status | Críticos | High | Medium | Low |
|----------------------------|--------|----------|------|--------|-----|
| Secrets & Credentials      | ✅     | 0 | 0 | 0 | 0 |
| Access Control / Auth      | n/a    | 0 | 0 | 0 | 0 |
| Business Logic             | n/a    | 0 | 0 | 0 | 0 |
| Privacy & Dados Pessoais   | ✅     | 0 | 0 | 0 | 1 |
| Frontend / Builds          | ⚠️     | 0 | 0 | 0 | 1 |
| Supply Chain               | ✅     | 0 | 0 | 0 | 0 |
| Infra / Desktop            | ⚠️     | 0 | 0 | 0 | 2 |

**Veredito Final**: GO com restrições (após correções: resta só a assinatura do .exe)
**Justificativa**: nenhum segredo, nenhuma rede, sem dependências externas, roda sem admin (`asInvoker`). Restrições são de distribuição: binário sem assinatura e hooks globais que antivírus costumam sinalizar.

## Achados

### [LOW] Binário sem code signing + hooks globais de teclado/mouse
- **Status**: Confirmada
- **Localização**: `src/Input.cs:36-37` (WH_KEYBOARD_LL / WH_MOUSE_LL); `dist/*.exe`
- **Evidência**: hooks instalados; o callback só mapeia atalhos — não grava nem envia teclas (verificado).
- **Impacto**: SmartScreen/antivírus podem marcar como suspeito; usuário não tem como verificar autenticidade de um .exe baixado.
- **Remediação**: publicar via GitHub Releases com SHA-256 no texto da release; assinar o .exe (certificado de code signing ou Azure Trusted Signing) antes de vender/publicar; explicar no README que o hook é só para atalhos.

### [LOW] Comandos `exec` vindos do config.json
- **Status**: Confirmada (por design)
- **Localização**: `src/WindowManager.cs:1636, 1692-1700`; `config.json` em `%APPDATA%\MiniWin`
- **Contraprova**: o arquivo é do próprio usuário, mesmo nível de privilégio — não há escalada. Só vira vetor de persistência para um malware que já roda na conta.
- **Remediação**: opcional — documentar no README que `exec` executa qualquer comando.

### [LOW] Programas chamados por nome curto (`notepad.exe`, `wt.exe`)
- **Status**: Potencial
- **Localização**: `src/Program.cs:169,185`; `src/Config.cs:55,185`
- **Contraprova**: ShellExecute resolve via App Paths/System32; exploração exige escrita em pasta do PATH do usuário (já comprometido).
- **Remediação**: opcional — usar `Environment.SystemDirectory + "\\notepad.exe"`.

### [LOW] log.txt grava nomes de processo/classe de janela
- **Status**: Confirmada
- **Localização**: `src/Config.cs:218`, `src/WindowManager.cs:953`
- **Impacto**: local, só nomes de processo (sem títulos de janela nem teclas). Baixo.
- **Remediação**: limitar tamanho do log (ex.: rotacionar em 1 MB).

### [INFO] `dist/` com 18 executáveis antigos
- `.gitignore` cobre só `bin/` e `obj/`. Se o projeto subir pro GitHub, não versionar `dist/`; distribuir só a versão atual pela aba Releases. Nenhum caminho pessoal (`C:\Users\...`) ou .pdb encontrado nos binários.

### [INFO] Pontos verificados sem problema
- Autostart: `HKCU\...\Run` com caminho entre aspas (sem unquoted path).
- JSON: `JavaScriptSerializer` sem `TypeResolver` (sem desserialização insegura).
- Nenhum código de rede (Http/Socket/URL).
- Novo `LoadImageW` (ícone do recurso 32512) — sem risco; fallback para o ícone desenhado se falhar.

## Top 5 Recomendações
1. Release no GitHub com SHA-256 publicado.
2. Assinar o .exe antes de vender/publicar.
3. Adicionar `dist/` ao `.gitignore`.
4. README: explicar o hook de teclado e o `exec`.
5. Rotacionar `log.txt`.

## Checklist de Liberação
- [x] Nenhum secret no código/binários
- [x] Sem permissões elevadas
- [x] Sem dependências de terceiros
- [x] Hash SHA-256 gerado no build (`dist\MiniWin.exe.sha256`)
- [ ] Binário assinado (code signing — passo do ElChef)
- [x] `dist/` no `.gitignore`

## Correções aplicadas (2026-12-03)
- `.gitignore`: `dist/` adicionado.
- `src/Config.cs` (Log.Write): log rotaciona em 1 MB → `log.old.txt`.
- `src/Program.cs`: Bloco de Notas chamado pelo caminho completo (`System32\notepad.exe`).
- `build.bat`: gera `dist\MiniWin.exe.sha256` e mostra o hash ao final.
- `README.md`: seção "Segurança e privacidade" (hook só para atalhos, `exec`, log, verificação de hash).
- Revalidação: nenhuma chamada a `notepad.exe` por nome curto restante. `wt.exe` mantido por nome curto (alias do Windows Terminal, não tem caminho fixo).
- Pendente: compilar com `build.bat` (sem .NET SDK no ambiente de análise) e assinar o .exe.
