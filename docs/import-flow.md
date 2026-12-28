# Como funciona a importação

Todo dia às 9h, o programa traz da CVM as carteiras dos fundos da lista e as deixa prontas para a API. Esta página desenha esse caminho duas vezes: sem termos técnicos, para quem quer entender a ideia, e com as pastas e as tabelas, para quem cuida do código.

## Sem termos técnicos

A carteira só vai à tela depois de três conferências. Se uma falha, fica a última boa.

![Todo dia às 9h, o programa baixa da CVM o que mudou, separa os fundos da lista, deixa a carteira legível e a entrega para a tela. No caminho há três conferências: do arquivo, da soma e da gestora. Se uma falha, a tela mantém a última carteira boa.](images/import-flow.svg)

| Conferência | Quando falha |
|---|---|
| 1. O arquivo | Não veio como a CVM costuma mandar: está cortado, sem uma coluna, com outro mês ou com um tipo de ativo desconhecido. Também falha se mais da metade das carteiras não passa na segunda conferência. O programa recusa o arquivo inteiro |
| 2. A soma | Difere mais de 5% do patrimônio, ou o patrimônio é zero. Também falha a carteira com o patrimônio igual ao do mês anterior até nos centavos e a que usa preços de outro mês |
| 3. A gestora | Ocultou mais de 20% da carteira, o que muitas fazem por 90 dias |

A terceira é a que mais barra: 65 de 249 ETFs em uma lista de teste, com os arquivos da CVM de 26/12/2026. A segunda barrou 3.

A última carteira boa fica na tela até o fim do quinto mês depois do dela, nos ETFs, e do oitavo, nos outros fundos. Depois disso, ou se nunca houve uma boa, a tela mostra só o motivo.

## Com as pastas e as tabelas

Seis pastas de `src/FundPortfolio.Ingestion/Features` rodam em ordem, cada uma grava as suas tabelas, e a API só lê as views.

![O comando ingest roda seis pastas em ordem. DownloadSourceFiles grava no Blob e em ingestion.SourceFile. ImportPortfolios, MatchIssuers, NameAssets, ExpandPortfolios e PublishPortfolios gravam no schema portfolio. A API lê só as views do schema pub.](images/import-flow-tables.svg)

### Onde olhar quando algo falha

Os números são os do desenho. Quando a execução termina com erro, o AKS tenta mais uma vez.

| O que houve | Onde olhar | Como a execução termina |
|---|---|---|
| Uma pasta falhou | No log. As seguintes usam o que já está no banco | Com erro |
| 1. O arquivo veio errado | `ingestion.SourceFile`, coluna `RejectionReason`. O programa pede o arquivo de novo a cada execução, até vir um bom | Com erro |
| 2. A carteira não soma 100% | `portfolio.Portfolio`, coluna `RejectionReason` | Sem erro |
| 3. A gestora ocultou a carteira | `pub.vw_Coverage`, coluna `HiddenUntil`, que diz até que dia | Sem erro |

Nome e descrição errados se corrigem em `NameAssets`; empresa e setor, em `MatchIssuers`. As duas refazem tudo a cada execução, e a correção entra na seguinte. Se o arquivo foi lido errado, corrija `ImportPortfolios` e rode `reprocess`.

### Quem grava e quem lê cada tabela

Toda leitura fica à direita da gravação: uma pasta só lê o que as anteriores gravaram. Antes de mudar uma tabela, veja na linha dela quais pastas a leem. `SourceFile` e `vw_FundList` ficam no schema `ingestion`; as outras, no `portfolio`.

| Tabela | Download<br>SourceFiles | Import<br>Portfolios | Match<br>Issuers | Name<br>Assets | Expand<br>Portfolios | Publish<br>Portfolios | views<br>`pub` |
|---|:-:|:-:|:-:|:-:|:-:|:-:|:-:|
| Blob `cvm-source-files`<br>arquivos como vieram da CVM | **grava** | lê | lê | | | | |
| `SourceFile`<br>situação de cada arquivo | **grava** | lê e **grava** | lê e **grava** | | | | |
| `vw_FundList`<br>view da sua lista de fundos | | lê | | lê | lê | lê | lê |
| `Portfolio`<br>fundo, mês, versão e patrimônio | | **grava** | | lê | lê | lê | lê |
| `Holding`<br>ativos que a gestora declarou | | **grava** | | lê | lê | lê | lê |
| `DeclaredAsset`<br>o que cada fundo diz do ativo | | **grava** | lê | lê | | | |
| `Issuer`<br>empresa por trás de cada código | | | **grava** | lê | | | |
| `Asset`<br>nome, emissor e setor do ativo | | | | **grava** | lê | lê | lê |
| `LookThroughPortfolio`<br>carteira com os fundos abertos | | | | | **grava** | lê | lê |
| `LookThroughHolding`<br>ativos dessa carteira | | | | | **grava** | lê | lê |
| `Publication`<br>carteira que vale em cada mês | | | | | | **grava** | lê |

Cada pasta também lê a própria tabela, para gravar só o que mudou. Em `SourceFile`, `ImportPortfolios` e `MatchIssuers` gravam só a situação do arquivo. A sétima pasta, `MigrateDatabase`, cria e atualiza as tabelas e views. Ela roda antes de cada instalação ou atualização do programa, não todo dia.
