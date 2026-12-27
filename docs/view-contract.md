# Contrato das views

A API lê cinco views, todas no schema `pub`. O usuário dela entra na role `portfolio_reader`, que lê essas views e mais nada.

| View | Uma linha por | Para quê |
|---|---|---|
| `vw_CurrentPortfolio` | Fundo da lista com carteira | Cabeçalho da tela |
| `vw_LookThroughHolding` | Fundo e ativo final | **A lista de ativos da tela**, com os fundos de dentro abertos |
| `vw_DeclaredHolding` | Fundo e ativo | A carteira como a gestora declarou, sem abrir os fundos de dentro |
| `vw_HoldingHistory` | Fundo, mês e ativo final | Todos os meses guardados |
| `vw_Coverage` | Fundo da lista | Por que um fundo está sem carteira ou com carteira antiga |

Um fundo só aparece se estiver na lista. Se a lista tiver o mesmo CNPJ com dois tickers, as views o trazem uma vez para cada um: nesse caso, filtre também por `Ticker`.

## O que a tela precisa respeitar

- **Mostre a data inteira, junto do título da lista**, em todo fundo: "Carteira de 30/09/2026". É o `ReferenceDate`, o último dia do mês da carteira. A carteira nunca é a de hoje: em um ETF ela pode ter cinco meses, e nos outros fundos, oito. `PublishedAt` é a hora em que o sistema publicou, em UTC, e não serve para isso.
- **Diga por que a carteira é antiga.** Se o `Status` do fundo em `vw_Coverage` não é `Open`, escreva o motivo ao lado da data: "Carteira de 30/09/2026. A gestora oculta a seguinte até 29/01/2027". Há uma frase para cada caso [na tabela de `Status`](#vw_coverage).
- **Trate os valores em reais como daquela data.** `NetAssetValue` e `MarketValue` não servem como o patrimônio de hoje: o SPUB11 aparece com os R$ 13,7 milhões de julho e em novembro tinha R$ 0,5 milhão. O que explica o fundo é o peso.
- **No ETF, leve o usuário à página do próprio ETF**, onde a CVM obriga a manter a carteira do dia. O endereço não está nos arquivos da CVM: ele precisa vir do seu cadastro.
- **Aceite que a data volte.** Se a gestora oculta uma carteira já publicada, ou a troca por outra com erro, as views voltam ao último mês bom.
- **Use `Presentation`.** Em alguns ETFs a lista de ativos não explica o produto, e mostrá-la sozinha engana. A tabela abaixo diz o que escrever em cada caso.
- **Não guarde a carteira por conta própria.** Ela sai das views sozinha depois de `DisplayUntil`. Se a API usa cache, ele não pode passar dessa data.
- **Cite a fonte e a licença**, como a licença exige: "Fonte: Portal Dados Abertos da CVM, sob licença ODbL".
- **Use `SortOrder`.** Ele põe os ativos primeiro, do maior para o menor, depois as obrigações e por fim os derivativos. A carteira tem 57 linhas na mediana e passa de 4 mil em alguns fundos: mostre as maiores e pagine o resto.
- **Não mostre peso em derivativo.** Nele `Weight` é nulo, porque o arquivo da CVM não diz o tamanho da posição. Escreva só o nome e o vencimento.
- **Não recalcule os pesos.** A soma de `Weight`, `HiddenPercentage` e `UndetailedPercentage` dá 100. Se faltar algo, mostre "oculto pela gestora" e "não detalhado" como linhas.

### Como apresentar cada fundo

| `Presentation` | O que há na carteira | O que a tela pode dizer |
|---|---|---|
| `Holdings` | A lista de ativos explica o fundo | A lista, com a data |
| `SingleAsset` | Um ativo só tem 90% ou mais do dinheiro. É o caso do IVVB11, que compra um ETF nos Estados Unidos | "Este ETF investe em iShares Core SP500", com o nome que está em `SortOrder = 1`. Alguns nomes não dizem nada ao cliente, como "CME Ind USD" no QBTC11: é o que a gestora escreveu, e a CVM não tem outro. Nesses, use a descrição do ETF no seu cadastro |
| `Futures` | O ETF inteiro ou uma parte dele está em contratos futuros, que não têm peso na lista. O dinheiro fica em Tesouro Selic e operação compromissada, como garantia. O OURO11 é todo assim; o BITC11, uns 40% | "Este ETF usa contratos futuros, que não têm peso na lista. O Tesouro Selic e a operação compromissada são a garantia deles", e o nome dos futuros |
| `Unidentified` | Mais de 20% do dinheiro está em ativos que o arquivo não diz quais são. No AURO11, a gestora escreveu "82" no lugar do nome | "A gestora não informou à CVM quais são os ativos". Não mostre a lista, que só repete "nome não informado" ou "debênture não identificada" |

## `vw_CurrentPortfolio`

| Coluna | Tipo | O que é |
|---|---|---|
| `Cnpj` | `char(14)` | CNPJ sem pontuação. É texto: desde julho de 2026 ele pode ter letras |
| `Ticker` | `varchar(20)` | Da sua lista, em maiúsculas e sem espaços em volta. Nulo quando o fundo não tem |
| `FundName` | `nvarchar(250)` | Da sua lista. Sem ele, o nome na CVM |
| `ReferenceDate` | `date` | Último dia do mês da carteira |
| `NetAssetValue` | `decimal(19,2)` | Patrimônio líquido em reais, na data da carteira |
| `HiddenPercentage` | `decimal(19,6)` | Quanto do patrimônio a gestora oculta. No máximo 20 |
| `UndetailedPercentage` | `decimal(19,6)` | O que falta para 100. Costuma ser menos de 0,5. Pode ser negativo |
| `AssetCount` | `int` | Linhas em `vw_LookThroughHolding` |
| `PublishedAt` | `datetime2` | Quando esta carteira passou a valer, em UTC |
| `Presentation` | `varchar(12)` | O que explica o fundo ao investidor: `Holdings`, `SingleAsset`, `Futures` ou `Unidentified` |
| `DisplayUntil` | `date` | Último dia na tela, em UTC. Depois dele, o fundo sai das views, mesmo que o programa tenha parado de rodar |

## `vw_LookThroughHolding`, `vw_DeclaredHolding` e `vw_HoldingHistory`

As três têm as mesmas colunas.

| Coluna | Tipo | O que é |
|---|---|---|
| `Cnpj`, `Ticker`, `ReferenceDate` | | Como acima |
| `SortOrder` | `int` | Ordem na tela, a partir de 1 |
| `AssetCode` | `varchar(60)` | Código de negociação, como `PETR4`, `RENTA5` ou `IAU`. No título público, o código Selic |
| `Isin` | `varchar(12)` | Quando algum fundo o informa |
| `AssetName` | `nvarchar(250)` | **Linha principal**, como "Banco do Brasil" ou "Tesouro Selic 01/09/2028" |
| `AssetDescription` | `nvarchar(250)` | **Linha de apoio**, como "BBAS3, ação ordinária" ou "LFT". Pode ser nula |
| `AssetType` | `varchar(20)` | Veja a tabela abaixo |
| `Sector` | `nvarchar(100)` | Setor da empresa na CVM. Só em ação, unit e recibo de subscrição |
| `Issuer` | `nvarchar(150)` | Quem emitiu. Some por ela para juntar as debêntures e ações da mesma empresa |
| `MaturityDate` | `date` | Vencimento, quando há |
| `Country` | `nvarchar(60)` | Só nos ativos no exterior |
| `HeldFundCnpj` | `char(14)` | O fundo ou ETF por trás da cota. Se ele também estiver na prateleira, leve o usuário à página dele |
| `Quantity` | `decimal(28,8)` | No futuro, o número de contratos. Nula quando parte do ativo vem de um fundo de dentro, ou quando não bate com o preço dos outros fundos |
| `MarketValue` | `decimal(19,2)` | Em reais. Negativo nas obrigações |
| `Weight` | `decimal(19,6)` | Percentual do patrimônio, de 0 a 100. Negativo nas obrigações, nulo nos derivativos |
| `HoldingKind` | `varchar(10)` | `Asset` soma, `Liability` subtrai e `Derivative` fica fora da soma: é futuro, ou swap declarado pelo valor do contrato |

Duas coisas mudam entre a carteira declarada e as outras duas views, além dos fundos abertos:

- **Uma linha de caixa.** Dinheiro em conta, valores a receber, valores a pagar e outras obrigações viram "Caixa e valores a liquidar". Um ETF que vendeu ações no último dia do mês e comprou outras tem, por dois dias, 29% a receber e 29% a pagar. Separadas, as linhas assustam; juntas, dão 0,7%.
- **Futuro sem peso.** O arquivo traz o ajuste do dia, que o OURO11 declara como obrigação de 0,16%. O ajuste entra na linha de caixa, e o contrato aparece sem valor nem peso.

| `AssetType` | O que é |
|---|---|
| `Stock`, `Unit`, `Bdr`, `SubscriptionRight` | Ação, unit, BDR, recibo ou bônus de subscrição |
| `Etf`, `Fund` | Cota de ETF brasileiro; cota de outro fundo, inclusive FII |
| `Foreign` | Ativo no exterior, inclusive ETF |
| `GovernmentBond`, `Repo` | Título público; operação compromissada |
| `Debenture`, `BankDeposit`, `PrivateCredit` | Debênture; CDB, letra financeira e outros títulos de banco; CRI, CRA, nota comercial e o resto do crédito |
| `Option`, `Future`, `Swap`, `Forward` | Opção, futuro, swap, termo |
| `Cash` | Caixa e valores a liquidar. Em `vw_DeclaredHolding`, só o dinheiro em conta |
| `Receivable`, `Payable` | Valores a receber, valores a pagar. Só em `vw_DeclaredHolding` |
| `Other` | O que a gestora lançou como "outros" |

## `vw_Coverage`

| Coluna | O que é |
|---|---|
| `Cnpj`, `Ticker`, `FundName` | Como acima |
| `Status` | Situação do mês mais recente que o fundo entregou |
| `CurrentReferenceDate` | Data da carteira que está na tela. Nulo quando não há nenhuma |
| `HiddenUntil` | Só em `Hidden`: até que dia a gestora oculta a carteira seguinte à da tela. Nulo se esse dia já passou: a carteira entra quando a CVM refizer o arquivo |

| `Status` | O que aconteceu | O que a tela pode dizer |
|---|---|---|
| `Open` | A carteira mais recente está publicada | "Carteira de 30/11/2026" |
| `Hidden` | A gestora ocultou mais de 20% da carteira, ou um fundo de dentro fez isso | "Carteira de 30/09/2026. A gestora oculta a seguinte até 29/01/2027" |
| `Rejected` | A soma dos ativos fica a mais de 5% do patrimônio, mais da metade dele está em ações com preço diferente do que os outros fundos declaram no mesmo dia, ou o patrimônio é o do mês anterior até o centavo, sinal de que a gestora entregou de novo a carteira antiga | "Carteira de 31/10/2026. A mais nova que a gestora entregou à CVM tem erro" |
| `NotDelivered` | O fundo não aparece nos dois últimos meses, ou não aparece no último e a carteira anterior passou de `DisplayUntil` | "Carteira de 31/08/2026. A gestora ainda não entregou outra" |
| `Outdated` | A carteira é do mês mais novo que temos e mesmo assim passou de `DisplayUntil`. Os arquivos pararam de chegar: o atraso é do nosso sistema ou da CVM, não da gestora | "Carteira em atualização" |
| `NotFound` | O CNPJ não está em nenhum arquivo. Pode ser FII, que a CVM publica em outro lugar, o CNPJ do fundo no lugar do CNPJ da classe, ou um erro de digitação na lista | "Carteira não disponível" |

Quando `CurrentReferenceDate` é nulo, não há carteira para mostrar, e fica só o motivo: "A gestora oculta a carteira até 29/12/2026". Quando `HiddenUntil` é nulo, tire a data: "A gestora oculta a seguinte".

Para tirar um fundo da tela, tire o CNPJ da lista. Ele sai das views na hora, e a carteira guardada continua no banco.

Um fundo que entrou hoje na lista aparece como `NotFound` até a execução seguinte.

## Consultas de exemplo

A frase da data. É uma linha por fundo da lista, mesmo que ele não tenha carteira:

```sql
select Status, CurrentReferenceDate, HiddenUntil
from pub.vw_Coverage
where Cnpj = '10406511000161';
```

Cabeçalho e as dez maiores posições de um ETF:

```sql
select FundName, ReferenceDate, NetAssetValue, HiddenPercentage, UndetailedPercentage, AssetCount, Presentation, DisplayUntil
from pub.vw_CurrentPortfolio
where Cnpj = '10406511000161';

select AssetName, AssetDescription, Weight, HeldFundCnpj
from pub.vw_LookThroughHolding
where Cnpj = '10406511000161' and SortOrder <= 10
order by SortOrder;
```

Peso por setor e por empresa:

```sql
select Sector, sum(Weight) as Weight
from pub.vw_LookThroughHolding
where Cnpj = '10406511000161' and Sector is not null
group by Sector
order by Weight desc;

select Issuer, count(*) as Assets, sum(Weight) as Weight
from pub.vw_LookThroughHolding
where Cnpj = '10406511000161' and Issuer is not null
group by Issuer
order by Weight desc;
```

Passe o CNPJ como `char(14)`, o tipo da coluna. Se a API o passar como `nvarchar`, o SQL Server converte a coluna e deixa de usar o índice.
