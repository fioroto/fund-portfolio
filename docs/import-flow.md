# Como funciona a importação

Todo dia às 9h, um script busca na CVM as carteiras dos fundos da lista, separa as que podem ir à tela e as envia à API, que só grava. Esta página desenha esse caminho duas vezes: sem termos técnicos, para quem quer entender a ideia, e com as pastas e as tabelas, para quem cuida do código.

## Sem termos técnicos

A carteira só é gravada depois de três conferências. Se uma falha, a tela segue com a última boa.

![Todo dia às 9h, o script baixa da CVM o que mudou, separa os fundos da lista, deixa a carteira legível e a envia para a API, que só grava. No caminho há três conferências: do arquivo, da soma e da gestora. Se uma falha, a carteira nova não é gravada e a tela segue com a última boa.](images/import-flow.svg)

| Conferência | Quando falha |
|---|---|
| 1. O arquivo | Não veio como a CVM costuma mandar: está cortado, sem uma coluna, com outro mês ou com um tipo de ativo desconhecido. Também falha se mais da metade das carteiras não passa na segunda conferência. O script recusa o arquivo inteiro e usa a versão anterior dele |
| 2. A soma | Difere mais de 5% do patrimônio, ou o patrimônio é zero. Também falha a carteira com o patrimônio igual ao do mês anterior até nos centavos e a que usa preços de outro mês |
| 3. A gestora | Ocultou mais de 20% da carteira, o que muitas fazem por 90 dias. Até 20%, a carteira é gravada e diz quanto está oculto e até que dia |

A terceira é a que mais barra: a carteira mais recente de 65 dos 250 ETFs de uma lista de teste, com os arquivos da CVM de 26/12/2026. A segunda barrou 3.

Uma carteira gravada também pode sair. Se a gestora a oculta depois, ou a troca por outra que não soma, o script a apaga. Por quanto tempo mostrar a última boa é escolha da tela: [Como ler as carteiras](reading-portfolios.md) traz uma sugestão.

## Com as pastas e as tabelas

Sete pastas de `capture/fund_capture/features` trabalham em ordem. Cada uma recebe o que as anteriores montaram, na memória, e só a última envia algo. A API grava em duas tabelas, e a tela lê as duas.

![O script em Python roda sete pastas em ordem. download_source_files grava os arquivos em disco. import_portfolios, match_issuers, name_assets, expand_portfolios e select_portfolios trabalham na memória. send_portfolios envia as carteiras à API em .NET, que grava nas tabelas Portfolio e Holding do schema portfolio. A API da tela lê as duas.](images/import-flow-tables.svg)

O que cada pasta recebe e entrega está em uma função só, `run`, de [`pipeline.py`](../capture/fund_capture/pipeline.py). Os tipos que passam de uma para outra estão em [`model.py`](../capture/fund_capture/shared/model.py).

### Onde olhar quando algo falha

Os números são os do desenho. Quando o script termina com erro, o log diz o motivo, e a execução do dia seguinte tenta de novo.

| O que houve | Onde olhar | Como o script termina |
|---|---|---|
| A API não respondeu no começo, ou a lista de fundos está vazia | No log. O script para antes de baixar | Com erro |
| A CVM não respondeu | No log. O script segue com os arquivos que já tem | Com erro |
| 1. O arquivo veio errado | No log, com o nome do arquivo e o que há de errado nele. O script o pede de novo a cada dia, até vir um bom | Com erro |
| 2. A carteira não soma 100% | No log, com o fundo, o mês e quanto ela soma | Sem erro |
| 3. A gestora ocultou a carteira | No log, com o fundo, o mês, quanto está oculto e até que dia | Sem erro |
| Mais de 20% das carteiras gravadas seriam apagadas de uma vez | No log. Nada foi enviado. Se a mudança estiver certa, aumente `max_removed_at_once` por uma execução | Com erro |
| A API recusou uma carteira ou parou no meio | No log, com o fundo, o mês e a resposta. O que já foi enviado vale | Com erro |

Nome e descrição errados se corrigem em `name_assets`; empresa e setor, em `match_issuers`; leitura do arquivo, em `import_portfolios`. O script refaz as contas dos 12 meses a cada execução, e a correção entra na seguinte.
