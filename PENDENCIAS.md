# Pendências

## Abertas

## Resolvidas

### PEND-019 — GIF de demo abre com erro de leitura do log de eventos
- Prioridade: P4
- Categoria: geral
- Data: 2026-11-30
- Local: tools/Overtune.Demo/Program.cs
- Problema: O primeiro quadro de docs/images/demo.gif (README) mostra 'Could not read the Windows event log' e 'No problems found' antes dos dados de exemplo; já estava no GIF da 2.5.0
- Impacto: não avaliado
- Evidência: Demo opened Diagnostics before showing sample data, so the real load ran (FakeRunner: event log error, real C: free space); now Show() before navigating; tour throws if any command runs (proved with the old order); record-demo.cmd regenerated docs/images/demo.gif, frame 0 = loading state, frame 16 = sample report
- Solução sugerida: a definir
- Origem: redesenho do resumo (direção A)
- Resolvido: 2026-12-01

### PEND-022 — Modo portátil: pasta com centenas de arquivos
- Prioridade: P4
- Categoria: geral
- Data: 2026-11-30
- Local: tools/make-portable.ps1
- Problema: sem arquivo único (single-file extrairia bibliotecas nativas para %TEMP% do cliente) a pasta fica com muitos arquivos
- Impacto: confusão visual, sem efeito funcional
- Evidência: make-portable: PublishSingleFile + IncludeNativeLibrariesForSelfExtract=false + native .pdb removed; folder 231 -> 6 files (+ollama, smartctl), app 207 -> 95 MB; %TEMP%\.net unchanged after running Overtune.exe and otune.exe; UI and bundled Ollama checked
- Solução sugerida: single-file com DOTNET_BUNDLE_EXTRACT_BASE_DIR em data\
- Origem: modo portátil
- Resolvido: 2026-11-30

### PEND-021 — Modo portátil: driver de GPU AMD/Intel pode gravar cache no perfil do PC do cliente
- Prioridade: P4
- Categoria: geral
- Data: 2026-11-30
- Local: src/Overtune.Core/Ai/BundledOllama.cs
- Problema: o filho já roda com USERPROFILE, HOME, LOCALAPPDATA, APPDATA, TEMP, TMP e CUDA_CACHE_PATH no pendrive (`ProfileVariables`), mas um driver que resolve pastas pela API de known folders (não por variável) ainda grava no perfil real; não auditado em PC com AMD/Intel
- Impacto: pode sobrar cache de driver no PC do cliente
- Evidência: ProfileVariables/Get-ProfileVariables: LOCALAPPDATA/APPDATA = home\AppData\Local|Roaming (where SHGetKnownFolderPath resolves from USERPROFILE); test Bundled_ollama_children_that_ask_windows_for_app_data_get_the_stick_folders_too fails with old paths, passes now; dotnet test 315/315
- Solução sugerida: rodar o pendrive num PC AMD/Intel e comparar %LOCALAPPDATA% antes/depois
- Origem: modo portátil
- Resolvido: 2026-11-30

### PEND-020 — Modo portátil: caminho de download do Ollama oficial sem teste ponta a ponta
- Prioridade: P4
- Categoria: geral
- Data: 2026-11-30
- Local: tools/make-portable.ps1
- Problema: `-OllamaVersion` (download do zip e sha256sum.txt do release) só tem a conferência de hash testada em unidade; o download real não foi exercitado para não baixar GBs
- Impacto: um formato de release diferente (nome do zip, layout) só aparece na primeira montagem real
- Evidência: a lista oficial usa `./nome` e o script recusava todo release; corrigido com teste no formato real; `make-portable.cmd -OllamaVersion latest` montou a pasta com v0.40.19 (SHA256 conferido, ollama.exe --version ok)
- Solução sugerida: a definir
- Origem: modo portátil
- Resolvido: 2026-11-30

### PEND-018 — Actions de CI/release em Node 20 e sem SHA fixo
- Prioridade: P3
- Categoria: geral
- Data: 2026-11-30
- Local: .github/workflows/release.yml, .github/workflows/ci.yml
- Problema: actions/checkout@v4 e actions/setup-dotnet@v4 usam Node 20 (descontinuado, forçado para Node 24) e estão por tag, não por SHA
- Impacto: não avaliado
- Evidência: checkout v7.0.1 e setup-dotnet v6.1.0 (node24) fixados por SHA, CI com permissions contents: read; commit aba530e, run CI 46525071472 verde sem aviso de Node 20
- Solução sugerida: a definir
- Origem: release 2.5.0
- Resolvido: 2026-11-30

### PEND-017 — Espaço: percentuais com cores sem significado e barras sempre vermelhas
- Prioridade: P3
- Categoria: UiUx
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/SpaceView.axaml:65
- Problema: 8-space-pt-BR-light.png: '81%' verde-azulado, '11%' roxo, '8%' laranja; barras de proporção em vermelho (cor de erro e acento) para pastas normais.
- Impacto: não avaliado
- Evidência: Barras neutras, vermelho só com 50% ou mais; percentuais já eram muted (cores eram franja de ClearType); SpaceLookTests.Only_a_folder_holding_half_or_more_gets_a_red_bar, mutation check
- Solução sugerida: Percentual em muted e barra neutra; vermelho só acima de um limite.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-016 — Lista de 48 ajustes densa, sem separadores e tag de contrapartida apagada
- Prioridade: P3
- Categoria: UiUx
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/TweaksView.axaml
- Problema: 10-tweaks-pt-BR-light.png: linhas sem separador, metadados pequenos e cinza, 'Contrapartida' como texto cinza minúsculo, toggle longe do texto (x≈1090 x texto em 285).
- Impacto: não avaliado
- Evidência: Divisória entre linhas, tag Contrapartida com ícone e borda (AA), notas na cor do texto; TweakListLookTests (4 testes), mutation check
- Solução sugerida: Separador sutil entre linhas, tag de contrapartida com ícone ou borda e contraste AA, metadados com mais contraste.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-015 — Diálogo de limpeza: título fraco e 'Apagar' pré-selecionado
- Prioridade: P3
- Categoria: UiUx
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/MainWindow.axaml:118
- Problema: 4-confirm-pt-BR-light.png: título 'Limpar 11,2 GB?' com peso parecido com o corpo; o seletor Apagar/Lixeira/Quarentena marca a opção destrutiva por padrão, com destaque fraco; o overlay escurece pouco.
- Impacto: não avaliado
- Evidência: Título h1, scrim mais escuro e Lixeira como padrão (Settings.Mode); SettingsDefaultsTests.A_fresh_install_sends_personal_files_to_the_recycle_bin; docs e CHANGELOG
- Solução sugerida: Título em tamanho de seção, Lixeira ou Quarentena como padrão para arquivos pessoais, selecionado com destaque claro e overlay mais escuro.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-014 — Subtítulo de Configurações fala só de limpeza; 'Ajustes' x 'Configurações'
- Prioridade: P3
- Categoria: UiUx
- Data: 2026-11-30
- Local: src/Overtune.Desktop/ViewModels/MainViewModel.cs
- Problema: 6-settings-pt-BR-light.png: subtítulo 'Como a limpeza funciona neste PC.', mas a página tem idioma, administrador, IA e regras. No menu, 'Ajustes' (Tweaks) e 'Configurações' são quase sinônimos.
- Impacto: não avaliado
- Evidência: Subtítulo de Configurações cobre idioma, permissões, IA e regras; pt-BR Tweaks = Otimizações (docs pt-BR atualizados); AccessibilityTests The_settings_subtitle_names_*, mutation check
- Solução sugerida: Subtítulo geral ('Idioma, permissões e limpeza'). Em pt-BR, renomear Ajustes para 'Otimizações'.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-013 — Largura do conteúdo varia entre páginas e abas
- Prioridade: P3
- Categoria: UiUx
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/SettingsView.axaml:9
- Problema: 6-settings termina em x≈1020 (MaxWidth 760); Ajustes, Atualizações e Monitor em x≈1135; Histórico (5-history) em x≈1152, sem a margem da barra de rolagem; 8-space em 1084.
- Impacto: não avaliado
- Evidência: Estilo :is(Control).page (MaxWidth 1000, margem 16) em todas as páginas e toasts; AccessibilityTests Every_page_lines_up_at_the_same_width, mutation check
- Solução sugerida: Padronizar MaxWidth e margem direita em todas as páginas e abas.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-012 — Botões e toggles desabilitados quase invisíveis e sem motivo
- Prioridade: P3
- Categoria: UiUx
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/OptimizeView.axaml
- Problema: 7-optimize-pt-BR-light.png: 'Compactar', 'Limitar a 5%', 'Otimizar (TRIM)' e o primário rosa 'Otimizar o que precisa' (branco sobre rosa claro). 10-tweaks: toggles desabilitados cinza-claro. Nada diz 'precisa de administrador'. ToggleSwitch:disabled = Opacity 0.45 (Styles.axaml:73).
- Impacto: não avaliado
- Evidência: Botão desabilitado neutro (não vermelho apagado) e motivo em tooltip/HelpText (AdminReason, DisabledReason); AccessibilityTests Without_administrator_rights_* e A_switched_off_main_button_is_neutral_*
- Solução sugerida: Texto ou tooltip do motivo junto ao controle. Sem admin, deixar clicável e oferecer reabrir como administrador.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-011 — Banners com estilos diferentes entre páginas
- Prioridade: P3
- Categoria: UiUx
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/DisksView.axaml:29
- Problema: 0-disks, 13-updates e 5-history usam infobars brancos com barra lateral e botão ghost sem borda ('Reabrir como administrador' parece texto). 10-tweaks e 16-update-errors usam toasts coloridos com fundo cheio. Em Discos há dois avisos seguidos com estilos diferentes.
- Impacto: não avaliado
- Evidência: Classe Border.banner compartilhada (success/attention/error) em todas as páginas, Reabrir como admin com borda; AccessibilityTests Every_banner_* e The_reopen_as_administrator_*
- Solução sugerida: Uma classe de banner (ícone, texto e ação) com variantes info, atenção, erro e ok. Ação como botão com borda.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-010 — Dados de exemplo em inglês nas telas pt-BR (renders e GIF)
- Prioridade: P3
- Categoria: UiUx
- Data: 2026-11-30
- Local: tests/Overtune.Tests/DemoData.cs:177
- Problema: 2-result-pt-BR-light.png: resumo da IA, categorias ('Browser and app cache') e motivos em inglês. 0-disks-pt-BR: nota de admin em inglês. 4-confirm: 'Ações do sistema: empty the recycle bin.'. Origem: DemoData com textos fixos em inglês. O app real passa por L.T (ex.: AppCachesScanner.cs:38, DiskService.cs:43).
- Impacto: não avaliado
- Evidência: DemoData via L.T/L.F com chaves reais; DemoDataLanguageTests.The_sample_scan_reads_in_the_interface_language; renders e demo.gif regenerados
- Solução sugerida: Passar os textos do DemoData por L.T/L.F com as chaves que já existem no pt-BR e usar os títulos dos scanners.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-009 — Dois avisos flutuantes empilhados cobrem os botões de preset
- Prioridade: P3
- Categoria: UiUx
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/TweaksView.axaml:99
- Problema: 15-notices-pt-BR-light.png: toast verde e nota amarela de reinício cobrem o texto e os botões de Presets. 16-update-errors: o toast cobre o topo do card e o botão 'Atualizar 6'. Flutuar foi pedido do dono para não empurrar a página; o problema é o empilhamento sobre ações.
- Impacto: não avaliado
- Evidência: Status e aviso de reinício num só toast com um fechar; TweakNoticeTests (3 testes)
- Solução sugerida: Manter flutuante, mas unir a nota de reinício ao toast (um só aviso), ou reservar o topo da lista enquanto houver aviso. Sumir sozinho após alguns segundos quando for sucesso.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-008 — Item selecionado e focado se confundem em nav, abas e grupos
- Prioridade: P3
- Categoria: Accessibility
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/Styles.axaml:540
- Problema: Selecionado: NavSelectedBrush (#EAEAEA sobre #F9F9F9 no claro; sutil no escuro) mais a barra vermelha. Sem estado de foco próprio. Visual: item ativo no escuro quase só pela barra (14-dashboard-en-dark.png).
- Impacto: não avaliado
- Evidência: NavSelectedBrush mais forte (claro e escuro) e segmento selecionado preenchido; AccessibilityTests The_selected_sidebar_item_stands_out_* (Light/Dark)
- Solução sugerida: :focus-visible com contorno de 2px distinto do fundo de selecionado e fundo de selecionado mais forte no escuro.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-007 — Ícones de estado (Path.status) sem nome acessível
- Prioridade: P3
- Categoria: Accessibility
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/CleanerStyles.axaml:284
- Problema: Path.status marca ok, atenção, erro e ocupado em tiles, rodapé de admin, toasts e linhas de erro, sem AutomationProperties. O estado só chega pela forma e pela cor. WCAG 1.1.1 e 1.4.1.
- Impacto: não avaliado
- Evidência: Path.status/empty com AccessibilityView Raw (estado já está no texto); AccessibilityTests State_icons_are_hidden_from_the_screen_reader
- Solução sugerida: AutomationProperties.Name ('Sucesso', 'Atenção', 'Erro') ou AccessibilityView=Raw quando o texto ao lado já diz o estado.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-006 — Alvos clicáveis menores que 44 px
- Prioridade: P3
- Categoria: Accessibility
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/Styles.axaml:294
- Problema: Button.btn MinHeight 32, subtle 40, link 24; trilha do ToggleSwitch 40x20; nav 36-40; CheckBox de cerca de 20x20 em Apps, History, Results e Updates. Visual: filtros e 'Marcar visíveis' em 3-items, 'Compactar' em 7-optimize e ações ghost em 12-apps e 13-updates com 28-30 px. A meta do projeto (ui.md) é 44.
- Impacto: não avaliado
- Evidência: MinHeight/MinWidth 44 em botões, campos, checkbox, nav, spinner e área de toque do ToggleSwitch; AccessibilityTests Everything_clickable_is_at_least_44_* e A_switch_answers_a_click_beside_its_track
- Solução sugerida: MinHeight 44 em .btn e segmentos, linha inteira clicável para os CheckBox e área de clique maior no ToggleSwitch. Parte disso está no Styles.axaml compartilhado.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-005 — Medidor (Gauge) não expõe valor ao leitor de tela
- Prioridade: P3
- Categoria: Accessibility
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/Gauge.cs:8
- Problema: Gauge herda de Control e só sobrescreve Render: sem OnCreateAutomationPeer, Name nem RangeValue. O valor só existe no TextBlock vizinho, que o nome fixo do tile esconde. WCAG 1.1.1 e 4.1.2.
- Impacto: não avaliado
- Evidência: Gauge com AutomationPeer IRangeValueProvider somente leitura; AccessibilityTests A_gauge_reports_its_value_as_a_read_only_range
- Solução sugerida: AutomationPeer com IRangeValueProvider somente leitura (0-100) e Name do recurso, ou marcar o Gauge como Raw e garantir a leitura do texto do valor.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-004 — Nome fixo dos tiles do Resumo esconde o estado do leitor de tela
- Prioridade: P2
- Categoria: Accessibility
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/DashboardView.axaml:13
- Problema: Cada Button.tile tem AutomationProperties.Name fixo ('Diagnostics', 'Disks', ...), que tem precedência sobre o conteúdo. Por isso o veredito, os detalhes e os percentuais não são lidos. WCAG 1.3.1 e 4.1.2.
- Impacto: não avaliado
- Evidência: Tiles com HelpText ligado ao estado (Spoken); AccessibilityTests A_dashboard_tile_tells_*, The_monitor_tile_reads_out_*
- Solução sugerida: Compor o nome com o estado (propriedade AutomationName no VM: 'Diagnóstico: {Title}. {Detail}') ou usar HelpText com o resumo.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-003 — Avisos e toasts aparecem sem anúncio ao leitor de tela
- Prioridade: P2
- Categoria: Accessibility
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/TweaksView.axaml:101
- Problema: Toasts (Tweaks, Updates, Apps) e alertas do MainWindow (Error, LastReport) só alternam IsVisible. Não há nenhum AutomationProperties.LiveSetting em Views/*.axaml. WCAG 4.1.3.
- Impacto: não avaliado
- Evidência: LiveSetting Polite/Assertive em toast, banner, live e alert; AccessibilityTests Every_notice_on_a_page_is_announced_* e An_error_notice_interrupts_*
- Solução sugerida: LiveSetting Assertive nos erros e Polite em sucesso e notas, no Border.toast e no alert/infobar de status.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-002 — Diálogo de confirmação sem foco inicial nem foco preso
- Prioridade: P2
- Categoria: Accessibility
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/MainWindow.axaml:115
- Problema: Border.scrim com Border.dialog no mesmo Panel da janela, sem código de foco. Tab sai do diálogo para nav e botões de fundo. Ao abrir, o foco não vai ao diálogo; ao fechar, não volta. Sem nome acessível nem papel de diálogo. WCAG 2.4.3, 2.1.2 e 4.1.2.
- Impacto: não avaliado
- Evidência: Foco vai para Cancelar, Tab cicla no diálogo, página atrás desabilitada, foco volta ao botão Limpar; AccessibilityTests Opening_the_cleanup_dialog_*, The_page_behind_*, Closing_*, mutation check
- Solução sugerida: Focar Cancelar ao abrir e restaurar o foco ao fechar. Desabilitar o Grid de fundo enquanto IsConfirmOpen. Dar AutomationProperties.Name={Binding ConfirmTitle} ao diálogo.
- Origem: auditoria de agente
- Resolvido: 2026-11-30

### PEND-001 — Sem indicador de foco de teclado (toggles, botões, nav, abas)
- Prioridade: P2
- Categoria: Accessibility
- Data: 2026-11-30
- Local: src/Overtune.Desktop/Views/Styles.axaml:67
- Problema: O ControlTheme de ToggleSwitch troca o template e só tem :pointerover, :checked e :disabled. Nenhum .axaml do projeto tem :focus-visible nem FocusAdorner (busca por 'focus' só acha AutomationProperties). Quem usa teclado não vê o controle focado em Ajustes, Configurações, nav, abas, Button.btn e ToggleButton.option. WCAG 2.4.7 e 2.4.11.
- Impacto: não avaliado
- Evidência: Falso positivo: o foco já tinha moldura; AccessibilityTests (testes de moldura de foco) e render 18-keyboard-focus. dotnet test 271/271
- Solução sugerida: Estilos :focus-visible com contorno de 2px em TextBrush para ToggleSwitch (#Track), Button.btn, ListBoxItem (nav, tabs, groups, findings) e ToggleButton.option. Styles.axaml vem do ai-engine-tools: corrigir lá ou sobrescrever em CleanerStyles.axaml.
- Origem: auditoria de agente
- Resolvido: 2026-11-30
