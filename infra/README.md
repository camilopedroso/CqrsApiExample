# Deploy no Azure

Como subir a API num ambiente de estudo no Azure, sem nenhuma senha:

- a API roda no **Azure Container Apps**, a partir do `Dockerfile`, e
  escala até zero sem tráfego;
- ela entra no **Container Registry**, no **Azure SQL** e no **Key Vault**
  com uma **identidade gerenciada** (managed identity) user-assigned;
- o único segredo (a chave de assinatura do JWT) fica no Key Vault;
- a telemetria vai para o **Application Insights** pelo OpenTelemetry.

Tudo é descrito em [`main.bicep`](main.bicep). Os comandos abaixo são para
o **PowerShell**, rodados da raiz do repositório.

## Por que Container Apps, e não App Service

A primeira versão usava App Service, mas a assinatura de estudo tinha
**cota zero** de instâncias de App Service (F1 e B1) em todas as regiões
testadas. Pedir aumento de cota leva tempo; o Container Apps tem outra
cota e ainda escala até zero.

## O que é criado e quanto custa

| Recurso | Plano | Custo |
|---|---|---|
| Container Apps | Consumo, 0,25 vCPU / 0,5 GiB, de 0 a 1 réplica | Há uma cota mensal gratuita de vCPU-segundos e GiB-segundos; com o app escalando a zero, fica nela. |
| Container Registry | Basic | Cerca de US$ 5/mês, cobrado por dia. |
| Azure SQL Database | Serverless, oferta gratuita | US$ 0 até 100.000 vCore-segundos e 32 GB por mês; ao esgotar, o banco **pausa** até o mês seguinte (não cobra). Um banco gratuito por assinatura. |
| Key Vault | Standard | Centavos (cobra por operação). |
| App Configuration | Free | US$ 0 (1.000 requisições/dia, 10 MB). Uma store Free por assinatura. |
| Log Analytics + Application Insights | Por GB | 5 GB/mês grátis; o workspace tem teto de 0,1 GB/dia. |

**Atenção ao banco gratuito:** o outbox da API consulta o banco a cada 2 s,
então o banco só pausa quando a API escala para zero (alguns minutos sem
requisições). Cada hora com a API acordada gasta 1.800 vCore-segundos.

## 1. Pré-requisitos

- [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) com
  Bicep (`az bicep version`; se faltar, `az bicep install`).
- Docker, .NET 10 SDK e as ferramentas do repositório: `dotnet tool restore`.
- Login na assinatura: `az login`; confira qual está ativa com
  `az account show --query name`.
- O provedor do Container Apps registrado na assinatura (uma vez só):
  `az provider register --namespace Microsoft.App --wait`.

## 2. Variáveis da sessão

```powershell
$rg = "rg-cqrsapi-study"
$location = "brazilsouth"

# Você será o administrador Entra do SQL (quem roda as migrations).
$me = az ad signed-in-user show --query "{id:id, upn:userPrincipalName}" | ConvertFrom-Json

# Seu IP público, para o firewall do SQL deixar as migrations passarem.
$myIp = Invoke-RestMethod "https://api.ipify.org"

# Chave do JWT: 48 bytes aleatórios. Ela só existe nesta variável e no Key
# Vault; não a grave em arquivo.
$bytes = [System.Security.Cryptography.RandomNumberGenerator]::GetBytes(48)
$jwtKey = [Convert]::ToBase64String($bytes)

$common = @("sqlAdminLogin=$($me.upn)", "sqlAdminObjectId=$($me.id)",
            "clientIpAddress=$myIp")
```

## 3. Primeira passada: tudo menos o app

O Container App não pode nascer antes da imagem existir no registry, então
o deploy tem duas passadas. Nesta, `containerImage` fica vazio.

```powershell
az group create --name $rg --location $location

# Antes de criar: o que vai acontecer (nada é alterado).
az deployment group what-if --resource-group $rg `
  --template-file infra/main.bicep --parameters $common jwtSigningKey=$jwtKey

$out = az deployment group create --name main --resource-group $rg `
  --template-file infra/main.bicep --parameters $common jwtSigningKey=$jwtKey `
  --query properties.outputs | ConvertFrom-Json

$registry = $out.registryName.value
$loginServer = $out.registryLoginServer.value
$identity = $out.identityName.value
$sqlServer = $out.sqlServerFqdn.value
$db = $out.sqlDatabaseName.value
```

## 4. Publicar a imagem

```powershell
docker build -t cqrsapi:v1 .

# Login no registry com a sua conta do Entra (não há usuário de registry).
az acr login --name $registry
docker tag cqrsapi:v1 "$loginServer/api:v1"
docker push "$loginServer/api:v1"
```

## 5. Criar as tabelas (migrations)

Fora de Development a API não aplica migrations sozinha (e a identidade
dela nem teria permissão de DDL). Quem aplica é você, o administrador do
SQL, com o login do `az login`:

```powershell
$adminConnection = "Server=tcp:$sqlServer,1433;Database=$db;" +
                   "Authentication=Active Directory Default;Encrypt=True;"

dotnet ef database update --project src/Infrastructure `
  --startup-project src/Api --connection $adminConnection
```

A primeira conexão pode levar até um minuto: o banco serverless está
pausado e precisa acordar. Num pipeline, o equivalente é um *migration
bundle* (`dotnet ef migrations bundle`), um executável que aplica as
migrations sem o SDK.

## 6. Dar acesso à identidade da API

A migration `AddApplicationRole` criou o papel `cqrs_api_app_role` (só
`SELECT/INSERT/UPDATE/DELETE` nos schemas `Accounts` e `Messaging`). Este
passo cria no banco o usuário da identidade e o põe nesse papel:

```powershell
dotnet run infra/grant-app-identity.cs -- $sqlServer $db $identity
```

## 7. Segunda passada: o app

Sem `jwtSigningKey`: o segredo que já está no Key Vault é mantido.

```powershell
$url = az deployment group create --name main --resource-group $rg `
  --template-file infra/main.bicep `
  --parameters $common containerImage="$loginServer/api:v1" `
  --query properties.outputs.containerAppUrl.value -o tsv
$url
```

Para publicar uma versão nova: `docker build`, `docker push` com outra tag
(`api:v2`) e repita este passo com a tag nova.

## 8. Conferir

```powershell
$email = "teste.$(Get-Random)@example.com"
$user = @{ name = "Ana"; surname = "Teste"; email = $email;
           password = "Senha.Segura.123" } | ConvertTo-Json
$created = Invoke-WebRequest -Method Post "$url/api/users" `
  -ContentType "application/json" -Body $user
$created.StatusCode          # 201
$created.Headers.Location    # https://...: os forwarded headers funcionam

$login = @{ email = $email; password = "Senha.Segura.123" } | ConvertTo-Json
$token = (Invoke-RestMethod -Method Post "$url/api/auth/login" `
  -ContentType "application/json" -Body $login).accessToken
Invoke-RestMethod "$($created.Headers.Location)" `
  -Headers @{ Authorization = "Bearer $token" }
```

A primeira requisição depois de um tempo parado demora alguns segundos: o
app está em zero réplicas e o banco, pausado.

Telemetria: no portal, abra o Application Insights do grupo de recursos e
vá em **Logs** (os dados levam uns minutos para chegar):

```kusto
AppRequests
| where TimeGenerated > ago(30m)
| summarize count() by Name, ResultCode

AppMetrics
| where Name == "cqrsapi.persistence.operation.duration"
| summarize count() by tostring(Properties.operation),
                       tostring(Properties.provider)

ContainerAppConsoleLogs_CL
| where Log_s has "Boas-vindas"
| project TimeGenerated, Log_s
```

## 9. Aceitar tokens do Microsoft Entra ID

Além do próprio login (`POST /api/auth/login`), a API aceita tokens
emitidos pelo Entra ID para o registro dela. O papel vem de uma **app role**
`Admin`, atribuída no Entra a usuários ou a aplicações (client credentials).

Registrar a API (uma vez):

```powershell
$app = az ad app create --display-name "CqrsApiExample API" `
  --sign-in-audience AzureADMyOrg --query "{appId:appId, id:id}" | ConvertFrom-Json
$scopeId = [guid]::NewGuid().ToString()
$roleId = [guid]::NewGuid().ToString()

# Tokens v2, o escopo access_as_user (delegado) e a app role Admin.
$body = @{
  identifierUris = @("api://$($app.appId)")
  api = @{
    requestedAccessTokenVersion = 2
    oauth2PermissionScopes = @(@{
      id = $scopeId; value = "access_as_user"; type = "User"; isEnabled = $true
      adminConsentDisplayName = "Acessar a CqrsApiExample API"
      adminConsentDescription = "Permite chamar a API em nome do usuario."
      userConsentDisplayName = "Acessar a CqrsApiExample API"
      userConsentDescription = "Permite chamar a API em seu nome." })
  }
  appRoles = @(@{
    id = $roleId; value = "Admin"; displayName = "Admin"; isEnabled = $true
    description = "Pode ler todos os usuarios da API."
    allowedMemberTypes = @("User", "Application") })
} | ConvertTo-Json -Depth 6
$body | Set-Content "$env:TEMP\entra-app.json" -Encoding utf8
az rest --method patch `
  --url "https://graph.microsoft.com/v1.0/applications/$($app.id)" `
  --body "@$env:TEMP\entra-app.json" --headers "Content-Type=application/json"

# Pré-autoriza a Azure CLI no escopo (só para testar pela linha de comando).
$azureCli = "04b07795-8ddb-461a-bbee-02f9e1bf7b46"
$pre = @{ api = @{ preAuthorizedApplications = @(@{
  appId = $azureCli; delegatedPermissionIds = @($scopeId) }) } } | ConvertTo-Json -Depth 5
$pre | Set-Content "$env:TEMP\entra-app.json" -Encoding utf8
az rest --method patch `
  --url "https://graph.microsoft.com/v1.0/applications/$($app.id)" `
  --body "@$env:TEMP\entra-app.json" --headers "Content-Type=application/json"

# O service principal (a "instância" do registro no tenant) e a app role
# Admin para você.
$sp = az ad sp create --id $app.appId --query id -o tsv
$assign = @{ principalId = $me.id; resourceId = $sp; appRoleId = $roleId } | ConvertTo-Json
$assign | Set-Content "$env:TEMP\entra-app.json" -Encoding utf8
az rest --method post `
  --url "https://graph.microsoft.com/v1.0/servicePrincipals/$sp/appRoleAssignedTo" `
  --body "@$env:TEMP\entra-app.json" --headers "Content-Type=application/json"
```

Ligar na API: repita a segunda passada (passo 7) com
`entraIdClientId=$($app.appId)`. O Bicep passa `EntraId__TenantId` e
`EntraId__ClientId` para o container.

Testar com um token do Entra pedido pela Azure CLI:

```powershell
$token = az account get-access-token --scope "api://$($app.appId)/.default" `
  --query accessToken -o tsv
Invoke-WebRequest "$url/api/users" -Headers @{ Authorization = "Bearer $token" }
```

Com a app role, `200`; sem ela, `403`. A atribuição leva alguns minutos
para aparecer na claim `roles`, e a Azure CLI guarda o token em cache: um
token pedido antes disso continua sem o papel até expirar (por isso o
`.default`, que é outra entrada no cache).

## 10. Feature flag no App Configuration

O Bicep cria uma store do App Configuration (sem chaves de acesso: só
identidades do Entra) e passa o endereço para a API em
`AppConfiguration__Endpoint`. A identidade da API lê a store (papel *App
Configuration Data Reader*), e você, o admin, pode mudar as flags (*Data
Owner*).

A flag `WelcomeEmail` liga e desliga o email de boas-vindas. Sem ela na
store, vale o `appsettings.json` (ligada). Criar e ligar:

```powershell
$store = az deployment group show --resource-group $rg --name main `
  --query properties.outputs.appConfigName.value -o tsv
az appconfig feature set --name $store --feature WelcomeEmail `
  --auth-mode login --yes
az appconfig feature enable --name $store --feature WelcomeEmail `
  --auth-mode login --yes
```

O papel pode levar um ou dois minutos para valer: um `403` logo depois do
deploy some ao repetir.

Ver a mudança sem deploy: desligue a flag
(`az appconfig feature disable ...`), espere 30 s (o intervalo de refresh)
e faça duas requisições: a primeira dispara a releitura, e um cadastro feito
depois dela não recebe o email. No Application Insights:

```kusto
AppTraces
| where TimeGenerated > ago(30m)
| where Message has "Boas-vindas"
| project TimeGenerated, Message
```

## 11. Apagar tudo

```powershell
az group delete --name $rg --yes
```

O Key Vault fica "apagado temporariamente" por 7 dias com o nome
reservado (proteção contra exclusão). Para recriar o ambiente antes disso,
use outro nome de grupo de recursos (o sufixo dos nomes vem dele) ou
recupere o cofre com `az keyvault recover --name <nome>`.

O registro no Entra ID fica fora do grupo de recursos: apague-o com
`az ad app delete --id <appId>`.
