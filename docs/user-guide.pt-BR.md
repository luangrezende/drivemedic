# Guia do usuário

[English](user-guide.md)

O Overtune descobre o que há de errado com um PC Windows, deixa ele mais rápido e cuida dos discos e SSDs. A barra
lateral tem Resumo, Diagnóstico, Monitor, Discos, Otimizações, Atualizações, Remover apps e Configurações. Discos reúne tudo sobre os discos em
abas no topo da página: Saúde, Limpeza, Resultados, Otimizar, Espaço e Histórico. Cada seção abaixo corresponde a uma
página ou aba.

## Administrador ou não

O app abre como usuário comum. Isso basta para analisar, limpar seus próprios arquivos, ver o mapa de espaço e testar
a velocidade. Direitos de administrador acrescentam:

- os dados completos de saúde (temperatura, vida restante, horas, dados gravados, erros) lidos pelo smartmontools;
- a instalação automática do smartmontools e do app de firmware do fabricante;
- a limpeza de áreas do sistema (Windows\Temp, sobras do Windows Update, repositório de componentes, arquivo de
  hibernação);
- otimizar e verificar discos, o Compact OS e o limite dos pontos de restauração;
- os ajustes que mudam o PC inteiro, e o ponto de restauração antes deles;
- remover apps do próprio Windows, para que as atualizações não os tragam de volta;
- atualizar programas sem o Windows pedir permissão para cada um.

"Reabrir como administrador", no pé da barra lateral, reinicia o app com elevação. Para abrir sempre com elevação,
ligue **Sempre abrir como administrador** nas Configurações.

## Resumo

A página inicial. O subtítulo diz quantas áreas pedem atenção. No alto, o uso de processador, memória e disco agora,
em barras com a faixa vermelha a partir de 90%, e os picos registrados; clique nas barras para abrir o Monitor.

Abaixo, uma linha por área com o estado dela em uma ou duas linhas:

| Área | Mostra |
|---|---|
| Diagnóstico | O veredito e o número de problemas, avisos e dicas |
| Discos | A pior saúde entre os discos e a lista de discos |
| Limpeza | Quanto a última análise pode liberar, e o espaço livre no C: |
| Otimizações | Quantos ajustes estão ligados, e quantos o Overtune alterou |
| Atualizações | Quantos programas têm versão nova no winget |
| Remover apps | Quantos apps talvez você não use, e quantos foram removidos |

As linhas mais urgentes vêm primeiro: problemas (x vermelho), depois atenção (alerta amarelo), depois o resto, e as
áreas que estão bem (check verde) por último. Uma linha que pede atenção diz o que fazer lá (por exemplo, Ver
atualizações). Clique numa linha para abrir a página.

## Diagnóstico

Ela lê o que o Windows já registra sobre os últimos 30 dias e transforma isso numa lista de
problemas, os mais graves primeiro. Cada problema diz quantas vezes aconteceu, quando foi a última e o que fazer, e a
maioria tem um botão que abre o lugar certo: Monitor de Confiabilidade, Gerenciador de Dispositivos, Gerenciador de
Tarefas, ou as abas Saúde, Otimizar ou Limpeza. Nada muda no PC; "Verificar de novo" lê tudo outra vez.

| O que ele procura | Onde o Windows registra |
|---|---|
| Telas azuis, com o nome do código de parada | Log do Sistema: WER-SystemErrorReporting 1001, Kernel-Power 41 |
| Desligar sem encerrar (queda de energia, congelamento, botão segurado) | Kernel-Power 41, EventLog 6008 |
| Reinícios do driver de vídeo | Display 4101 |
| Erros de hardware, fatais e corrigidos | WHEA-Logger 17, 18, 19, 47 |
| Problemas de disco: áreas danificadas, erros de leitura e gravação | disk 7, 11, 51, 153; drivers de armazenamento 129; saúde dos discos da aba Saúde |
| Erros do sistema de arquivos | Ntfs 55 |
| Programas que travam ou congelam 3 vezes ou mais | Log de Aplicativos: Application Error 1000, Application Hang 1002 |
| Serviços que param sempre | Service Control Manager 7031, 7034 |
| Pouca memória, e o programa que mais usou | Resource-Exhaustion-Detector 2004 |
| Dispositivos que não funcionam (os desativados ou desconectados ficam de fora) | Códigos de problema do Gerenciador de Dispositivos |
| Desgaste da bateria, de 75% da carga original para baixo | Capacidade da bateria informada pelo firmware |
| Disco do sistema quase cheio | Espaço livre na unidade do Windows |
| Sem reiniciar há duas semanas ou mais | Tempo desde que o Windows ligou |

Cada problema é um **Problema** (corrija), um **Aviso** (vale olhar) ou uma **Dica**. Com a IA local ligada, ela
escreve o resumo no topo; senão uma linha curta diz por onde começar. Sem direitos de administrador só a parte de saúde
dos discos fica menor.

## Monitor

O que o PC está fazendo agora, lido a cada segundo:

- **Processador, memória e disco mais ocupado**: o valor agora, o programa que mais usa e o último minuto em linha.
  "Disco mais ocupado" é o tempo ativo do disco que está trabalhando mais, que é o que faz o PC parecer travado mesmo
  com o processador parado.
- **O que está usando o PC**: os oito programas que mais usam processador, memória ou disco (escolha em "Ordenar
  por"). Um programa com vários processos, como um navegador, aparece uma vez com a contagem entre parênteses.
- **Picos**: quando o processador, a memória ou um disco fica acima de 90% por 15 segundos ou mais, o Overtune grava
  o pico com o programa que mais usou durante ele. Um pico curto não conta. A gravação roda enquanto o Overtune está
  aberto, em qualquer página, então dá para deixar aberto enquanto a lentidão acontece e olhar depois. "Limpar" esvazia
  a lista.

Funciona sem direitos de administrador. Alguns processos protegidos do sistema podem mostrar menos do que usam.

## Discos: Saúde

Um cartão por disco físico.

- **Saúde** é a pior das notas abaixo dela. Os limites:

  | Leitura | Pede atenção | Em risco |
  |---|---|---|
  | Vida útil usada (SSD) | 90% ou mais | — (100% ou mais continua "atenção": é a estimativa do fabricante, não um defeito) |
  | Blocos reserva (NVMe) | até 10 pontos acima do limite do fabricante | no limite ou abaixo |
  | Setores realocados | qualquer um | mais de 100 |
  | Setores pendentes | qualquer um | mais de 10 |
  | Erros de mídia, setores ilegíveis, erros de cabo (CRC) | qualquer um | — |
  | Alertas NVMe: temperatura, proteção contra queda de energia | qualquer um | — |
  | Alertas NVMe: reserva abaixo do mínimo, confiabilidade caiu, só leitura; autoteste falhou | — | qualquer um |
  | Temperatura, SSD | 70 °C | 80 °C |
  | Temperatura, HD | 50 °C | 60 °C |

- **Estimativa** projeta a vida restante em anos a partir das horas usadas até agora, a 8 horas por dia.
- **Espaço livre** de cada volume do disco.
- **Teste de velocidade** grava e lê um arquivo temporário de 1 GB sem o cache do Windows e mostra as velocidades
  sequencial e aleatória 4K. O arquivo é apagado no fim. O resultado é comparado com o normal para o tipo de disco (SSD
  NVMe, SSD SATA, HD); unidades USB são medidas mas não avaliadas.
- **Firmware**: o firmware só é atualizado pelo app oficial do fabricante (Kingston SSD Manager, Samsung Magician,
  Crucial Storage Executive, WD Dashboard, Solidigm, SeaTools, ADATA SSD ToolBox, Kioxia SSD Utility). O botão abre o
  app, instalando antes pelo winget quando existe pacote. O Overtune nunca grava firmware.

### Aviso automático

"Ligar aviso" cria uma tarefa agendada do Windows (`\Overtune\Disk health`) que roda `Overtune.exe --check-health`
todo dia ao meio-dia, ou assim que o PC ligar se estava desligado nesse horário. Ela compara cada disco com a última
verificação e mostra uma notificação do Windows quando:

- o nível de saúde piorou;
- setores realocados, setores pendentes ou erros de mídia aumentaram;
- apareceu um alerta crítico novo;
- a vida restante caiu para 10% ou menos.

A primeira verificação só avisa sobre um disco que já está em risco. Com direitos de administrador a tarefa roda
elevada e usa os dados completos de saúde; senão usa o que o Windows informa. "Desligar aviso" remove a tarefa.

## Discos: Limpeza e Resultados

"Analisar meu PC" roda as análises escolhidas em "O que analisar" e mostra quanto dá para liberar. A IA local escreve um
resumo curto. "Limpar" pede confirmação e depois executa o que está marcado. "Revisar item a item" (ou a aba
Resultados) mostra cada categoria com todos os itens, o tamanho, por que estão ali e uma sugestão: "Pode ir", "Você
decide" ou "Manter".

O que decide para onde as coisas vão:

- Arquivos temporários e caches que os programas recriam são sempre apagados direto: mandar para a Lixeira não
  liberaria espaço.
- Seus arquivos (instaladores, duplicados, arquivos grandes) seguem o modo escolhido em Configurações: Apagar, Lixeira
  (o padrão) ou Quarentena. A quarentena move para `%LOCALAPPDATA%\Overtune\quarantine` e dá para trazer de volta pelo
  Histórico.
- Arquivos grandes nunca vêm marcados, nem pela IA.
- Só cópias duplicadas óbvias vêm marcadas: nomes como "(1)" ou "- Cópia", ou um segundo download do mesmo arquivo.
  Duplicados dentro de perfis de navegador e repositórios de código são ignorados.

Para quem programa, duas categorias a mais aparecem só quando o PC tem algo para elas: caches de ferramentas de
programação (gerenciadores de pacotes, navegadores de teste) e pastas de build em projetos de código parados há um
tempo. Os discos do Docker e do WSL aparecem em "Lixeira e Windows" só se estiverem instalados. Quem não usa essas
ferramentas nunca os vê.

## Discos: Otimizar

- **Ajustes do Windows**: liga o TRIM e a otimização automática semanal se algum estiver desligado.
- **Espaço do Windows**: compacta os arquivos de sistema do Windows (Compact OS, de 2 a 4 GB, de 10 a 20 minutos,
  seguro e reversível com `compact /compactos:never`) e limita os pontos de restauração a 5% do volume. Só os pontos
  mais antigos além do limite são apagados.
- **Discos**: para cada volume, quando foi otimizado pela última vez e se precisa agora. SSDs recebem TRIM; HDs são
  desfragmentados. "Verificar erros" analisa o sistema de arquivos e corrige online o que der.

Tudo aqui usa as ferramentas do próprio Windows (`defrag`, `fsutil`, `schtasks`, `Repair-Volume`, `compact`,
`vssadmin`) e precisa de direitos de administrador.

## Otimizações

Cerca de 50 configurações do Windows para desempenho, jogos e privacidade, agrupadas pelo que fazem, com um botão cada.
Cada ajuste diz o que faz e, quando importa, a contrapartida (a gravação de jogos para de funcionar, a bateria acaba
mais rápido) e quando faz efeito (na hora, depois de sair da conta, depois de reiniciar).

| Grupo | Ajustes |
|---|---|
| Jogos | Modo de Jogo; sem gravação de jogos em segundo plano; plano de energia Alto desempenho ou Desempenho máximo; mais processador para jogos (agendador multimídia); sem limitação de rede; mais processador para o app em primeiro plano; sem limitação de energia; sem aceleração do mouse; o botão Xbox não abre a Game Bar; agendamento da GPU; otimizações de tela cheia desligadas; integridade de memória desligada |
| Velocidade e resposta | Apps de inicialização sem atraso; menus mais rápidos; repetição de tecla mais rápida; sem transparência e sem animações de janela e da barra de tarefas; inicialização rápida desligada; apps da Store e Edge sem rodar em segundo plano |
| Privacidade | Sem ID de publicidade, experiências personalizadas, histórico de atividades, Bing no Iniciar, pedidos de feedback, coleta de digitação e escrita à mão, reconhecimento de fala online ou rastreamento de apps abertos; só os dados de diagnóstico obrigatórios; atualizações só da Microsoft (sem compartilhar com outros PCs) |
| Incômodos do Windows | Extensões de arquivo visíveis; sem dicas, dicas na tela de bloqueio, recomendações no Iniciar, apps instalados sozinhos ou telas de "concluir a configuração"; Copilot, Recall e Widgets desligados |
| Serviços em segundo plano | Serviços de telemetria, mapas offline e demonstração de loja desligados; SysMain, indexação da pesquisa, serviços do Xbox e impressão desligados (cada um com sua contrapartida) |

- **Prontos**: Recomendado, Jogos e Privacidade ligam um grupo de ajustes de uma vez. Ajustes marcados como
  "Contrapartida" nunca entram num pronto; ligue você mesmo se quiser. Em notebook, os que gastam bateria ficam de fora.
- **Desfazer**: desligar um botão devolve o valor que existia antes do Overtune mudar. "Desfazer tudo" faz isso para
  todo ajuste que o app mudou. Um ajuste que você mesmo ligou no Windows volta para o padrão do Windows.
- **Ponto de restauração**: como administrador, o app cria um ponto de restauração do Windows antes da primeira mudança
  da sessão. O Windows faz no máximo um por dia, então um segundo no mesmo dia é pulado (o app avisa).
- **Administrador**: ajustes que mudam o PC inteiro (energia e agendador, agendamento da GPU, inicialização rápida,
  apps em segundo plano, dados de diagnóstico, Recall, Widgets, Edge, serviços) precisam de direitos de administrador;
  sem eles o botão fica travado.
- **Não existe neste PC**: um serviço que esta edição do Windows não tem nunca é criado; o botão fica travado.

Ajustes marcados como **Contrapartida** custam algo real: a integridade de memória desligada deixa o PC menos protegido
contra drivers maliciosos, o Desempenho máximo gasta mais energia, a indexação desligada deixa a pesquisa lenta, a
impressão desligada impede imprimir. Ficam de fora de propósito: truques de timer e de boot (BCD), mitigações de
segurança do processador, o Defender e o Windows Update, e qualquer coisa que só mexe em número de benchmark.

## Atualizações

Os programas com versão nova no winget (o gerenciador de pacotes do Windows), por nome, todos marcados. A lista é
verificada quando o app abre; "Verificar de novo" verifica outra vez.

- "Atualizar" pede confirmação e depois atualiza os programas marcados um depois do outro, em modo silencioso. Um
  programa aberto pode fechar durante a atualização.
- Cada linha tem seu próprio botão Atualizar, só para aquele programa, com a confirmação na própria linha.
- Abaixo das versões, um breve resumo do que mudou na versão nova, a partir das notas que o fabricante deu ao winget.
  "Ver todas as notas" abre o texto inteiro quando o resumo é cortado, e "Notas da versão" abre a página do fabricante
  no navegador. As notas vêm do repositório público do winget no GitHub; só o id do programa e a versão nova são
  pedidos. Programas sem notas lá mostram só as versões.
- Programas que você fixou no winget (`winget pin add`) ficam de fora.
- Um programa que falha fica na lista com o que o winget disse; os que atualizaram saem da lista.
- O Instalador de Aplicativo, que traz o próprio winget, é atualizado por último.
- Atualizações do Windows e de drivers chegam pelo Windows Update: "Abrir o Windows Update" abre ele.

Sem direitos de administrador, o Windows pode pedir permissão para programas que instalam para todos os usuários.

## Remover apps

Os apps que vieram com o Windows ou com o PC, de uma lista fixa. Nada fora da lista aparece, então a Store, o
Instalador de Aplicativo, Fotos, Calculadora, Bloco de Notas, Paint, Terminal, Ferramenta de Captura e Segurança do
Windows não podem ser removidos aqui.

- **Geralmente desnecessários**: Notícias, Clima, Dinheiro e Esportes, Dicas, Obter Ajuda, Hub de Feedback, o app
  Microsoft 365 (seus apps do Office ficam), Paciência, Clipchamp, Mapas, Filmes e TV, Pessoas, Email e Calendário,
  apps descontinuados (Skype, Cortana, Dev Home), Copilot e promoções como Candy Crush, TikTok e Disney+. Já vêm
  marcados.
- **Usados por algumas pessoas**: Xbox, Game Bar, Link to Phone, Teams, Outlook, To Do, Family Safety, Assistência
  Rápida, Media Player, Gravador de Som, Relógio, Notas Autoadesivas, Spotify e Netflix. Cada um diz o que para de
  funcionar; marque só se você não usa.

"Remover" pede confirmação antes. O app sai da sua conta; como administrador ele também sai do próprio Windows, então
contas novas e atualizações de recursos não o instalam de novo. **Removidos pelo Overtune** lista o que foi
removido; "Recuperar" abre o app na Microsoft Store. Só os apps que estão neste PC aparecem; um app que você instalar de
novo sai da lista de removidos.

## Discos: Espaço

As pastas que ocupam mais espaço, das maiores para as menores, com os arquivos soltos na pasta numa linha própria.
Clique numa pasta para entrar, use o botão voltar para subir, escolha outra unidade ou abra a pasta no Explorer. Pastas
que não puderam ser lidas por completo mostram o tamanho com "≥".

## Discos: Histórico

Toda ação, as mais novas primeiro. Itens em quarentena ou movidos têm um botão de restaurar. "Esvaziar quarentena"
apaga de vez o que está na quarentena.

## Configurações

- **Idioma**: inglês ou português do Brasil. Textos, números e datas mudam na hora.
- **Sempre abrir como administrador**: o app reabre com elevação toda vez que inicia, então toda ação funciona. O
  Windows pede permissão a cada vez.
- **Arquivos pessoais**: Apagar, Lixeira (o padrão) ou Quarentena (veja Limpeza).
- **IA local**: ligada ou desligada, o endereço do Ollama e o modelo (vazio escolhe um para você).
- **Regras**: quando um instalador conta como antigo, qual o tamanho de um "arquivo grande" e, para quem programa,
  quando um projeto de código conta como parado.
- **Pastas**: pastas extras para procurar instaladores, duplicados e arquivos grandes, e a opção de analisar só essas
  pastas. Quem programa também pode dizer onde ficam seus projetos; vazio, os lugares de costume são procurados.

## IA local

A IA roda no PC pelo Ollama. Ela recebe só nomes, tamanhos e datas dos arquivos, nunca o conteúdo, e nada é enviado
para lugar nenhum. Na primeira abertura o app instala o Ollama se precisar (winget, ou o instalador oficial depois de
conferir a assinatura digital), sobe o servidor e baixa um modelo que cabe no PC: qwen2.5 7B com 16 GB de RAM ou mais e
espaço livre suficiente, senão o 3B. Se não houver espaço para o modelo, ele espera a primeira limpeza e tenta de novo.
Durante uma análise ele só usa o que já está instalado e nunca baixa nada.

## Modo portátil (pendrive)

O modo portátil roda a ferramenta inteira, inclusive a IA local, a partir de um pendrive no PC do cliente, sem instalar
nada nele. O técnico monta o pendrive uma vez com `tools\make-portable.cmd` (veja o guia de desenvolvimento); ele leva
`Overtune.exe`, `otune.exe` (os dois autossuficientes, sem precisar do .NET), três bibliotecas gráficas que o app carrega
dali mesmo (nada é descompactado na pasta temporária do PC), um arquivo vazio chamado `portable.txt`, uma pasta `ollama`
e uma pasta `smartctl`.

- **A marca.** Com o `portable.txt` ao lado do exe, o modo portátil está ligado. Apague o arquivo para usar a cópia
  como uma normal.
- **Dados.** Configurações, histórico, quarentena e tudo de "Onde ficam os dados" vão para a pasta `data` ao lado do
  exe, nunca para `%LOCALAPPDATA%`. Os caminhos seguem o exe, então a letra da unidade pode mudar de um PC para outro.
  As pastas antigas do DriveMedic / PC Cleaner no PC não são lidas nem movidas.
- **IA local.** Se `ollama\ollama.exe` (com a pasta `lib`) estiver lá, o Overtune o inicia como processo filho, numa
  porta local livre, com os modelos em `ollama\models`; um Ollama já instalado no PC não é tocado. Ele para quando o
  Overtune fecha, mesmo que o Overtune caia. Neste modo o Overtune nunca instala o Ollama; um modelo que falte é baixado
  só para `ollama\models`, com o mesmo consentimento de sempre. Sem a pasta `ollama`, a análise usa só uma IA que já
  esteja rodando e não baixa nada. Os arquivos do próprio servidor (a chave, temporários, os caches do driver de vídeo,
  inclusive quando o driver pergunta ao Windows onde ficam os dados de apps) vão para `ollama\home`, não para o perfil
  do PC, e a configuração "Endereço do Ollama" não é usada.
- **Saúde dos discos.** Horas ligado, dados gravados e erros vêm do `smartctl\smartctl.exe` do pendrive, então o
  smartmontools nunca é instalado no PC. Sem essa pasta, Discos mostra só o que o Windows informa e avisa.
- **Fica de fora de propósito.** O aviso diário de saúde dos discos (uma tarefa agendada) e "Abrir sempre como
  administrador" ficam desligados, e as páginas avisam. "Reabrir como administrador" continua funcionando.
- **Formato da unidade.** Um arquivo de modelo pode passar de 4 GB, que o FAT32 não comporta. Formate o pendrive em
  exFAT ou NTFS.

O que você pede ao Overtune para mudar no PC (ajustes, apps removidos, limpeza) continua mudando nesse PC; o modo
portátil só mantém os arquivos, instalações e tarefas do próprio Overtune fora dele.

## Onde ficam os dados

Tudo fica em `%LOCALAPPDATA%\Overtune`:

| Arquivo | Conteúdo |
|---|---|
| `settings.json` | Suas configurações. |
| `journal.jsonl` | Toda ação, uma por linha; o Histórico lê daqui. |
| `plan.json` | O último plano salvo por `otune scan`. |
| `quarantine\` | Arquivos mandados para a quarentena. |
| `disk-health.json` | O último estado visto pelo aviso automático. |
| `tweaks.json` | Os valores que cada ajuste substituiu, para poder desfazer. |
| `spikes.jsonl` | Os picos gravados, um por linha (os 1.000 mais novos). |
| `removed-apps.json` | Os apps removidos pelo Overtune, com o link da Store. |

Apagar a pasta zera o app. Desligue o aviso antes, se estiver ligado.
