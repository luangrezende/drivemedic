# <img src="docs/images/logo.png" alt="" width="40" align="top"> Overtune

[English](README.md)

Uma ferramenta para Windows que descobre o que há de errado com o PC, deixa ele mais rápido e cuida dos discos: um
diagnóstico dos erros, travamentos e anomalias que o Windows registrou, um monitor ao vivo que grava os picos que deixam
o PC lento, cerca de 50 ajustes de desempenho, jogos e privacidade, remoção de apps pré-instalados, saúde dos discos
(S.M.A.R.T.), velocidade, firmware, otimização, mapa de espaço e limpeza revisada por uma IA local. Toda mudança pode
ser desfeita, e nada é apagado sem a sua confirmação. Antes se chamava PC Cleaner.

<p align="center">
  <a href="https://github.com/luangrezende/overtune/releases/latest/download/Overtune-win-x64.zip"><img src="https://img.shields.io/badge/Baixar_para_Windows-C8102E?style=for-the-badge&logo=windows&logoColor=white" alt="Baixar para Windows" height="48"></a>
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/luangrezende/overtune?style=for-the-badge&label=vers%C3%A3o&color=1f1f1f" alt="Última versão" height="48"></a>
</p>

![Overtune: resumo, diagnóstico, monitor, saúde dos discos, teste de velocidade, análise de limpeza revisada pela IA local, mapa de espaço, otimização, ajustes do Windows e remoção de apps](docs/images/demo.gif)

## Download

**[Baixar o Overtune para Windows](https://github.com/luangrezende/overtune/releases/latest/download/Overtune-win-x64.zip)** (`Overtune-win-x64.zip`, sempre a versão mais nova; as anteriores ficam
na [página de versões](../../releases)). Descompacte em qualquer pasta e abra `Overtune.exe`. O zip também traz
`otune.exe`, a versão de linha de comando.

- Windows 10 ou 11, 64 bits. O runtime do .NET vem junto; não precisa instalar mais nada.
- Rode como administrador para ver tudo. Sem isso o app funciona, mas mostra só o que o Windows informa sobre a saúde
  dos discos, e as limpezas e otimizações do sistema ficam desativadas. A barra lateral tem o botão "Reabrir como
  administrador", e nas Configurações dá para abrir o app sempre como administrador.
- A interface está em inglês e português do Brasil (Configurações > Idioma). Ela abre no idioma do Windows.

## O que ele faz

| Página | O que você ganha |
|---|---|
| Resumo | A página inicial: processador, memória e disco agora, e uma linha por área com o estado dela (problemas encontrados, saúde dos discos, espaço a liberar, ajustes ligados, atualizações, apps para remover), as mais urgentes primeiro. Clique numa linha para abrir a página. |
| Diagnóstico | O que o Windows registrou nos últimos 30 dias, já interpretado: telas azuis com o código de parada, desligamentos inesperados, reinícios do driver de vídeo, erros de hardware, erros de disco e do sistema de arquivos, programas e serviços que travam sempre, falta de memória e o programa responsável, dispositivos que não funcionam, desgaste da bateria, disco do sistema quase cheio e semanas sem reiniciar. Cada problema diz o que fazer e abre a ferramenta ou página certa do Windows. A IA local escreve um resumo curto. Só leitura: nada muda no PC. |
| Monitor | Processador, memória e o disco mais ocupado neste momento, com o último minuto em linha, e os programas que estão usando cada um (ordene por processador, memória ou disco). Quando um deles fica acima de 90% por 15 segundos ou mais, o pico é gravado com o programa responsável, enquanto o Overtune estiver aberto. Tudo fica no PC. |
| Discos | Tudo sobre os discos, em abas no topo da página: |
| &nbsp;&nbsp;Saúde | Saúde de cada disco: temperatura, vida restante com estimativa em anos, horas ligado, dados gravados, erros e setores ruins. Espaço livre por volume. Teste de velocidade (sequencial e aleatório 4K, leitura e gravação). Um botão que abre, ou instala, o app de firmware do fabricante. Um aviso diário opcional que mostra uma notificação do Windows quando um disco piora. |
| &nbsp;&nbsp;Limpeza | Procura o que pode sair e mostra quanto dá para liberar. Um clique limpa o que está marcado, depois de uma confirmação. |
| &nbsp;&nbsp;Resultados | Tudo o que a análise encontrou, por categoria, item a item. Cada item diz por que está ali e se pode sair. |
| &nbsp;&nbsp;Otimizar | TRIM nos SSDs e desfragmentação nos HDs pelo otimizador do Windows, liga o TRIM e a otimização automática se estiverem desligados, verifica e corrige erros do sistema de arquivos, compacta o Windows (Compact OS) e limita o espaço dos pontos de restauração. |
| &nbsp;&nbsp;Espaço | O que ocupa mais espaço, pasta por pasta. Clique para entrar, volte, troque de disco, abra no Explorer. |
| &nbsp;&nbsp;Histórico | O que foi limpo. Arquivos em quarentena e movidos podem ser restaurados. |
| Otimizações | Cerca de 50 configurações do Windows para desempenho, jogos e privacidade, um botão cada. Jogos: Modo de Jogo, os planos de energia Alto desempenho e Desempenho máximo (Ultimate Performance), mais processador para jogos, sem limitação de rede ou de energia, prioridade para o app em primeiro plano, sem aceleração do mouse, sem gravação de jogos em segundo plano, agendamento da GPU, otimizações de tela cheia e integridade de memória desligadas. Velocidade: apps de inicialização sem atraso, menus e repetição de tecla mais rápidos, sem animações nem transparência, Edge e apps da Store sem rodar em segundo plano. Privacidade e Windows: sem ID de publicidade, telemetria, histórico de atividades, coleta de digitação e fala, Bing no Iniciar, Copilot, Recall, Widgets, dicas, anúncios ou apps instalados sozinhos. Serviços em segundo plano que você pode não usar (telemetria, mapas, SysMain, indexação da pesquisa, Xbox, impressão). Os prontos (Recomendado, Jogos, Privacidade) ligam um grupo de uma vez. Ajustes com contrapartida avisam e nunca entram nos prontos. Tudo pode ser desfeito: o app guarda os valores anteriores e cria um ponto de restauração antes. |
| Atualizações | Os programas com versão nova no winget, todos marcados, cada um com um breve resumo do que mudou: atualize um ou todos de uma vez. Programas que você fixou no winget ficam de fora. Atualizações do Windows e de drivers abrem o Windows Update. |
| Remover apps | Os apps que vieram com o Windows ou com o PC e que a maioria nunca usa (Notícias, Clima, Paciência, Clipchamp, Copilot, Candy Crush e outras promoções), já marcados, e os que algumas pessoas usam (Xbox, Link to Phone, Teams) para você decidir. Como administrador eles também saem do próprio Windows, então as atualizações não os trazem de volta. Cada um pode ser instalado de novo pela Microsoft Store. |

![Resumo](docs/images/dashboard.png)

![Diagnóstico](docs/images/diagnostics.png)

| Limpeza | Otimizar | Espaço |
|---|---|---|
| ![Limpeza](docs/images/cleanup.png) | ![Otimizar](docs/images/optimize.png) | ![Espaço](docs/images/space.png) |

![Monitor](docs/images/monitor.png)

| Otimizações | Atualizações | Remover apps |
|---|---|---|
| ![Otimizações](docs/images/tweaks.png) | ![Atualizações](docs/images/updates.png) | ![Remover apps](docs/images/apps.png) |

As imagens mostram a interface em inglês; em Configurações > Idioma ela muda para português.

### O que a limpeza encontra

| Categoria | Exemplos | Vem marcado? |
|---|---|---|
| Temporários do Windows | Arquivos temporários, sobras do Windows Update, relatórios de erro, cache de shaders de jogos | Sim (alguns pedem administrador) |
| Cache de navegadores e apps | Chrome, Edge, Firefox, Spotify, Teams, Discord e outros | Sim (só cache; senhas, histórico e logins ficam) |
| Lixeira e Windows | Esvaziar a Lixeira, limpar depois das atualizações do Windows, o arquivo de hibernação | A Lixeira |
| Instaladores antigos | Instaladores e imagens de disco em Downloads e na Área de Trabalho que já foram usados | Os antigos |
| Arquivos duplicados | Cópias idênticas (comparadas byte a byte) | Só as cópias óbvias: "(1)", "- Cópia", baixado de novo |
| Arquivos grandes | Seus maiores arquivos pessoais, para você decidir | Nunca |
| Organizar Downloads | Separa Downloads em subpastas por tipo | Opcional; move em vez de apagar |

Se você programa, o Overtune também encontra caches de ferramentas de programação, pastas de build em projetos que
você não mexe há um mês e os discos do Docker e do WSL. Eles só aparecem quando existem no PC; veja o
[guia do usuário](docs/user-guide.pt-BR.md#discos-limpeza-e-resultados).

## Segurança

- A análise nunca apaga nada.
- Windows, Arquivos de Programas, as pastas raiz do seu perfil, perfis de navegador e repositórios de código são
  protegidos, e cada item é verificado de novo logo antes de ser mexido.
- Caches que os programas recriam são apagados direto (a Lixeira não liberaria espaço). Seus arquivos vão para onde
  você escolher: Apagar, Lixeira ou Quarentena, que dá para desfazer pelo Histórico.
- Firmware só é atualizado pelo app oficial do fabricante. O Overtune nunca grava firmware.
- Os ajustes só mudam configurações que podem voltar: os valores anteriores são guardados e, como administrador, um
  ponto de restauração vem antes. Mitigações de segurança do processador, o Defender e o Windows Update nunca são
  mexidos.
- Remover apps só oferece apps de uma lista fixa; a Store, o Instalador de Aplicativo, Fotos, Calculadora, Bloco de
  Notas, Terminal e Segurança do Windows nunca aparecem.
- As atualizações instalam só o que o winget lista, para o pacote e a origem exatos, em modo silencioso. O
  Instalador de Aplicativo, que traz o winget, fica por último.
- Toda ação fica registrada em `%LOCALAPPDATA%\Overtune\journal.jsonl`.

## IA local

Um modelo local (pelo [Ollama](https://ollama.com)) revisa instaladores antigos e arquivos grandes e escreve os resumos
das páginas Diagnóstico e Limpeza. Ele vê só nomes, tamanhos e datas dos arquivos e a lista de problemas, e nada sai do
PC. Ele se configura sozinho: na primeira abertura o app instala o Ollama se faltar (winget, ou o instalador oficial só
quando a assinatura digital é válida), sobe o servidor e baixa um modelo do tamanho certo para o PC. Dá para desligar
em Configurações.

## Modo portátil (pendrive)

O técnico pode rodar o Overtune, com a IA local, a partir de um pendrive no PC do cliente sem instalar nada:
`tools\make-portable.cmd` monta a pasta (apps autossuficientes, a marca `portable.txt`, um Ollama incluído e o leitor de saúde dos discos `smartctl`). Veja
[Modo portátil (pendrive)](docs/user-guide.pt-BR.md#modo-portátil-pendrive).

## Linha de comando

```
otune diagnose                erros, travamentos e anomalias que o Windows registrou
otune monitor                 acompanha processador, memória e disco e grava os picos
otune scan                    analisa e salva um plano (não apaga nada)
otune apply --dry-run         mostra o que o plano faria
otune apply                   limpa o que está marcado no plano
otune health                  saúde de cada disco
otune speed --letter C        teste de velocidade
otune optimize --dry-run      mostra o que seria otimizado
otune space D:\               o que ocupa mais espaço numa pasta
otune tweaks --preset gaming  liga os ajustes de jogos (sem opções, lista todos)
otune updates --all           atualiza todo programa com versão nova (sem opções, lista)
otune apps --suggested        remove os apps pré-instalados que geralmente ninguém usa
otune help                    todo o resto
```

Use `--lang pt-BR` para a saída em português. Referência completa (em inglês): [docs/cli.md](docs/cli.md).

## Documentação

- [Guia do usuário](docs/user-guide.pt-BR.md): cada página, os limites de saúde, o aviso, a IA e onde ficam os dados.
- [Linha de comando](docs/cli.md) (em inglês): todos os comandos e opções.
- [Desenvolvimento](docs/development.md) (em inglês): build, testes, arquitetura, traduções e versões.

## Compilar o código

```
dotnet test tests/Overtune.Tests
run.cmd
```

`run.cmd` compila o app e a linha de comando e abre o app; se a compilação falhar, a cópia que já está aberta continua
aberta. Precisa do SDK do .NET 10 no Windows. Veja [docs/development.md](docs/development.md).

## Licença

[MIT](LICENSE)
