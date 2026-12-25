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

- **Mostre a data.** `ReferenceDate` é o fim do mês da carteira, e ela pode ter de 1 a 7 meses. `PublishedAt` é a hora em que o sistema publicou, em UTC, e não serve para isso.
- **Cite a fonte e a licença**, como a licença exige: "Fonte: Portal Dados Abertos da CVM, sob licença ODbL".
- **Use `SortOrder`.** Ele põe os ativos primeiro, do maior para o menor, depois as obrigações e por fim os derivativos. A carteira tem 57 linhas na mediana e passa de 4 mil em alguns fundos: mostre as maiores e pagine o resto.
- **Não recalcule os pesos.** A soma de `Weight`, `HiddenPercentage` e `UndetailedPercentage` dá 100. Se faltar algo, mostre "oculto pela gestora" e "não detalhado" como linhas.

## `vw_CurrentPortfolio`

| Coluna | Tipo | O que é |
|---|---|---|
| `Cnpj` | `char(14)` | CNPJ sem pontuação. É texto: desde julho de 2026 ele pode ter letras |
| `Ticker` | `varchar(20)` | Da sua lista, em maiúsculas e sem espaços em volta. Nulo quando o fundo não tem |
| `FundName` | `nvarchar(250)` | Da sua lista. Sem ele, o nome na CVM |
| `ReferenceDate` | `date` | Último dia do mês da carteira |
| `NetAssetValue` | `decimal(19,2)` | Patrimônio líquido em reais |
| `HiddenPercentage` | `decimal(19,6)` | Quanto do patrimônio a gestora oculta. No máximo 20 |
| `UndetailedPercentage` | `decimal(19,6)` | O que falta para 100. Costuma ser menos de 0,5. Pode ser negativo |
| `AssetCount` | `int` | Linhas em `vw_LookThroughHolding` |
| `PublishedAt` | `datetime2` | Quando esta carteira passou a valer, em UTC |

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
| `Quantity` | `decimal(28,8)` | Nula quando parte do ativo vem de um fundo de dentro, ou quando não bate com o preço dos outros fundos |
| `MarketValue` | `decimal(19,2)` | Em reais. Negativo nas obrigações |
| `Weight` | `decimal(19,6)` | Percentual do patrimônio, de 0 a 100. Negativo nas obrigações, nulo nos derivativos fora da soma |
| `HoldingKind` | `varchar(10)` | `Asset` soma, `Liability` subtrai e `Derivative` fica fora da soma: é futuro ou swap declarado pelo valor do contrato |

| `AssetType` | O que é |
|---|---|
| `Stock`, `Unit`, `Bdr`, `SubscriptionRight` | Ação, unit, BDR, recibo ou bônus de subscrição |
| `Etf`, `Fund` | Cota de ETF brasileiro; cota de outro fundo, inclusive FII |
| `Foreign` | Ativo no exterior, inclusive ETF |
| `GovernmentBond`, `Repo` | Título público; operação compromissada |
| `Debenture`, `BankDeposit`, `PrivateCredit` | Debênture; CDB, letra financeira e outros títulos de banco; CRI, CRA, nota comercial e o resto do crédito |
| `Option`, `Future`, `Swap`, `Forward` | Opção, futuro, swap, termo |
| `Cash`, `Receivable`, `Payable` | Dinheiro em conta, valores a receber, valores a pagar |
| `Other` | O que a gestora lançou como "outros" |

## `vw_Coverage`

| Coluna | O que é |
|---|---|
| `Cnpj`, `Ticker`, `FundName` | Como acima |
| `Status` | Situação do mês mais recente que o fundo entregou |
| `CurrentReferenceDate` | Mês que está na tela. Nulo quando não há nenhum |
| `HiddenUntil` | Só em `Hidden`: quando a última posição oculta abre |

| `Status` | O que aconteceu | O que a tela pode dizer |
|---|---|---|
| `Open` | A carteira mais recente está publicada | |
| `Hidden` | A gestora ocultou mais de 20% da carteira, ou um fundo de dentro fez isso | "Carteira de agosto. As mais novas estão ocultas pela gestora até 28/02/2027" |
| `Rejected` | A soma dos ativos fica a mais de 5% do patrimônio | "A última carteira entregue à CVM está incompleta" |
| `NotDelivered` | O fundo não aparece nos dois últimos meses | "A gestora ainda não entregou carteiras mais novas" |
| `NotFound` | O CNPJ não está em nenhum arquivo. Pode ser FII, que a CVM publica em outro lugar, o CNPJ do fundo no lugar do CNPJ da classe, ou um erro de digitação na lista | "Carteira não disponível" |

Um fundo que entrou hoje na lista aparece como `NotFound` até a execução seguinte.

## Consultas de exemplo

Cabeçalho e as dez maiores posições de um ETF:

```sql
select FundName, ReferenceDate, NetAssetValue, HiddenPercentage, UndetailedPercentage, AssetCount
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
