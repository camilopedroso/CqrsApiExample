// ============================================================================
// Infraestrutura do CqrsApiExample no Azure (um ambiente de estudo).
//
// O que cria, num grupo de recursos:
// - Azure Container Apps (a API, a partir do Dockerfile), escalando até zero;
// - Container Registry, de onde o Container Apps baixa a imagem;
// - uma identidade gerenciada (user-assigned) que a API usa para tudo;
// - Azure SQL Database na oferta gratuita, só com login do Entra ID;
// - Key Vault com a chave de assinatura do JWT;
// - Application Insights sobre um Log Analytics workspace.
//
// Nenhuma senha sai daqui: a API entra no registry, no SQL e no Key Vault
// pela própria identidade, e o Key Vault guarda o único segredo.
// Passo a passo de uso: infra/README.md.
// ============================================================================

targetScope = 'resourceGroup'

// ----------------------------------------------------------------------------
// Parâmetros
// ----------------------------------------------------------------------------

@description('Região dos recursos. Padrão: a do grupo de recursos.')
param location string = resourceGroup().location

@description('Prefixo dos nomes dos recursos (letras minúsculas e números).')
@minLength(3)
@maxLength(10)
param namePrefix string = 'cqrsapi'

// Quem administra o SQL (só login do Entra ID). Passados na linha de comando,
// nunca gravados no repositório (que é público).
@description('UPN do administrador Entra do SQL (quem roda as migrations).')
param sqlAdminLogin string

@description('Object id (no Entra ID) do administrador do SQL.')
param sqlAdminObjectId string

@description('Tipo do administrador do SQL: um usuário ou um grupo.')
@allowed([
  'User'
  'Group'
])
param sqlAdminPrincipalType string = 'User'

// Para rodar as migrations da sua máquina. Vazio: nenhuma regra é criada.
@description('IP público de quem roda as migrations (regra no firewall).')
param clientIpAddress string = ''

// Gerada fora (veja o README) e gravada só no Key Vault. Vazia: o segredo
// que já está no Key Vault é mantido (assim a segunda passada do deploy
// não troca a chave e não invalida os tokens já emitidos).
@description('Chave de assinatura do JWT (32+ bytes), ou vazio para manter.')
@secure()
param jwtSigningKey string = ''

// Vazio na primeira passada: o registry ainda não tem a imagem, então o
// Container App não é criado. Na segunda, a imagem publicada (veja o README).
@description('Imagem da API no registry (ex.: cr...azurecr.io/api:v1).')
param containerImage string = ''

// O registro da API no Entra ID (veja o README). Vazio: a API só aceita o
// próprio token.
@description('Client id do registro da API no Entra ID, ou vazio.')
param entraIdClientId string = ''

// ----------------------------------------------------------------------------
// Nomes
// ----------------------------------------------------------------------------

// Sufixo estável por grupo de recursos: nomes globais (SQL, Key Vault,
// registry) precisam ser únicos no Azure inteiro.
var suffix = substring(uniqueString(resourceGroup().id), 0, 6)

var logAnalyticsName = 'log-${namePrefix}-${suffix}'
var appInsightsName = 'appi-${namePrefix}-${suffix}'
var keyVaultName = 'kv-${namePrefix}-${suffix}'
var sqlServerName = 'sql-${namePrefix}-${suffix}'
var sqlDatabaseName = 'CqrsApi'
var identityName = 'id-${namePrefix}-${suffix}'
// Nome de registry: só letras e números.
var registryName = 'cr${namePrefix}${suffix}'
var environmentName = 'cae-${namePrefix}-${suffix}'
var containerAppName = 'ca-${namePrefix}-${suffix}'
var appConfigName = 'appcs-${namePrefix}-${suffix}'

var jwtSecretName = 'Jwt-SigningKey'

// Papéis embutidos usados abaixo.
// "Key Vault Secrets User": só lê segredos.
var keyVaultSecretsUserRoleId = '4633458b-17de-408a-b874-0445c86b69e6'
// "AcrPull": só baixa imagens.
var acrPullRoleId = '7f951dda-4ed3-4680-a7ca-43fe172d538d'
// App Configuration Data Reader: lê chaves e feature flags.
var appConfigDataReaderRoleId = '516239f1-63e1-4d78-a4de-a74fb236a071'
// App Configuration Data Owner: lê e grava (para o admin mudar as flags).
var appConfigDataOwnerRoleId = '5ae67dd6-50cb-40e7-96ff-dc2bfa4b606b'

var deployApp = !empty(containerImage)

// Variáveis da API para aceitar tokens do Entra ID (só se configurado).
var entraIdEnv = empty(entraIdClientId)
  ? []
  : [
      {
        name: 'EntraId__TenantId'
        value: tenant().tenantId
      }
      {
        name: 'EntraId__ClientId'
        value: entraIdClientId
      }
    ]

// ----------------------------------------------------------------------------
// Observabilidade
// ----------------------------------------------------------------------------

resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: logAnalyticsName
  location: location
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
    // Teto diário de ingestão: um ambiente de estudo nunca deveria passar
    // disso, e o teto impede uma surpresa na fatura (5 GB/mês são grátis).
    workspaceCapping: {
      dailyQuotaGb: json('0.1')
    }
  }
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: appInsightsName
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logAnalytics.id
  }
}

// ----------------------------------------------------------------------------
// Identidade da API
// ----------------------------------------------------------------------------

// User-assigned (e não system-assigned): ela precisa existir, com permissão
// no registry e no Key Vault, ANTES do Container App, que já nasce baixando
// a imagem e lendo o segredo com ela.
resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: identityName
  location: location
}

// ----------------------------------------------------------------------------
// Key Vault
// ----------------------------------------------------------------------------

resource keyVault 'Microsoft.KeyVault/vaults@2024-11-01' = {
  name: keyVaultName
  location: location
  properties: {
    tenantId: tenant().tenantId
    sku: {
      family: 'A'
      name: 'standard'
    }
    // Permissões por RBAC (o modelo recomendado), não por access policies.
    enableRbacAuthorization: true
    softDeleteRetentionInDays: 7
    // Um segredo apagado não pode ser destruído antes do prazo acima.
    enablePurgeProtection: true
  }
}

resource jwtSecret 'Microsoft.KeyVault/vaults/secrets@2024-11-01' = if (!empty(jwtSigningKey)) {
  parent: keyVault
  name: jwtSecretName
  properties: {
    value: jwtSigningKey
  }
}

// Sem versão no fim: o Container Apps sempre lê a versão mais recente.
var jwtSecretUri = '${keyVault.properties.vaultUri}secrets/${jwtSecretName}'

// A identidade da API pode ler os segredos deste Key Vault, e só deste.
resource identityReadsSecrets 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(keyVault.id, identity.id, keyVaultSecretsUserRoleId)
  scope: keyVault
  properties: {
    roleDefinitionId: subscriptionResourceId(
      'Microsoft.Authorization/roleDefinitions',
      keyVaultSecretsUserRoleId
    )
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// ----------------------------------------------------------------------------
// Container Registry
// ----------------------------------------------------------------------------

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: registryName
  location: location
  sku: {
    name: 'Basic'
  }
  properties: {
    // Sem usuário e senha do registry: quem publica usa o próprio login do
    // Entra ("az acr login"); quem baixa, a identidade da API.
    // A leitura anônima (anonymous pull) fica desligada: é o padrão.
    adminUserEnabled: false
  }
}

resource identityPullsImages 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, identity.id, acrPullRoleId)
  scope: registry
  properties: {
    roleDefinitionId: subscriptionResourceId(
      'Microsoft.Authorization/roleDefinitions',
      acrPullRoleId
    )
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// ----------------------------------------------------------------------------
// App Configuration (configuração central e feature flags)
// ----------------------------------------------------------------------------

// Free: uma store por assinatura, 10 MB e 1.000 requisições por dia, sem
// custo. Sem chaves de acesso: só identidades do Entra, com papéis.
resource appConfig 'Microsoft.AppConfiguration/configurationStores@2024-05-01' = {
  name: appConfigName
  location: location
  sku: {
    name: 'free'
  }
  properties: {
    disableLocalAuth: true
  }
}

resource identityReadsConfiguration 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(appConfig.id, identity.id, appConfigDataReaderRoleId)
  scope: appConfig
  properties: {
    roleDefinitionId: subscriptionResourceId(
      'Microsoft.Authorization/roleDefinitions',
      appConfigDataReaderRoleId
    )
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// O admin (o mesmo do SQL) cria e muda as feature flags pela Azure CLI ou
// pelo portal.
resource adminManagesConfiguration 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(appConfig.id, sqlAdminObjectId, appConfigDataOwnerRoleId)
  scope: appConfig
  properties: {
    roleDefinitionId: subscriptionResourceId(
      'Microsoft.Authorization/roleDefinitions',
      appConfigDataOwnerRoleId
    )
    principalId: sqlAdminObjectId
    principalType: sqlAdminPrincipalType
  }
}

// ----------------------------------------------------------------------------
// Azure SQL
// ----------------------------------------------------------------------------

resource sqlServer 'Microsoft.Sql/servers@2023-08-01' = {
  name: sqlServerName
  location: location
  properties: {
    minimalTlsVersion: '1.2'
    // Sem login SQL (sem "sa"): só identidades do Entra ID entram.
    administrators: {
      administratorType: 'ActiveDirectory'
      azureADOnlyAuthentication: true
      login: sqlAdminLogin
      sid: sqlAdminObjectId
      principalType: sqlAdminPrincipalType
      tenantId: tenant().tenantId
    }
  }
}

// 0.0.0.0 é a regra especial "serviços do Azure": deixa o Container Apps
// conectar sem VNet. Em produção, prefira private endpoint + um ambiente
// do Container Apps dentro de uma VNet.
resource allowAzureServices 'Microsoft.Sql/servers/firewallRules@2023-08-01' = {
  parent: sqlServer
  name: 'AllowAllWindowsAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

resource allowClientIp 'Microsoft.Sql/servers/firewallRules@2023-08-01' = if (!empty(clientIpAddress)) {
  parent: sqlServer
  name: 'ClientIp'
  properties: {
    startIpAddress: clientIpAddress
    endIpAddress: clientIpAddress
  }
}

// Oferta gratuita: serverless, 100.000 vCore-segundos e 32 GB por mês, um
// banco por assinatura. AutoPause: ao esgotar o limite, o banco pausa até
// o mês seguinte em vez de cobrar.
resource sqlDatabase 'Microsoft.Sql/servers/databases@2023-08-01' = {
  parent: sqlServer
  name: sqlDatabaseName
  location: location
  sku: {
    name: 'GP_S_Gen5'
    tier: 'GeneralPurpose'
    family: 'Gen5'
    capacity: 2
  }
  properties: {
    useFreeLimit: true
    freeLimitExhaustionBehavior: 'AutoPause'
    // Pausa depois de 60 min sem conexões. O outbox consulta o banco a cada
    // 2 s, então ele só pausa quando a API escala para zero.
    autoPauseDelay: 60
    maxSizeBytes: 34359738368
    requestedBackupStorageRedundancy: 'Local'
  }
}

// ----------------------------------------------------------------------------
// Container Apps
// ----------------------------------------------------------------------------

resource environment 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: environmentName
  location: location
  properties: {
    // O console da API (stdout) vai para o mesmo workspace.
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logAnalytics.properties.customerId
        sharedKey: logAnalytics.listKeys().primarySharedKey
      }
    }
  }
}

// A API entra no SQL pela identidade user-assigned: "User Id" diz qual
// (o client id dela), sem senha.
var databaseConnectionString = join(
  [
    'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433'
    'Database=${sqlDatabaseName}'
    'Authentication=Active Directory Managed Identity'
    'User Id=${identity.properties.clientId}'
    'Encrypt=True'
  ],
  ';'
)

resource containerApp 'Microsoft.App/containerApps@2024-03-01' = if (deployApp) {
  name: containerAppName
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${identity.id}': {}
    }
  }
  properties: {
    managedEnvironmentId: environment.id
    configuration: {
      ingress: {
        external: true
        // A porta em que a imagem .NET escuta (EXPOSE 8080 no Dockerfile).
        targetPort: 8080
        allowInsecure: false
      }
      registries: [
        {
          server: registry.properties.loginServer
          identity: identity.id
        }
      ]
      // Referência ao Key Vault: o Container Apps lê o segredo com a
      // identidade e o entrega à API como variável de ambiente.
      secrets: [
        {
          name: 'jwt-signing-key'
          keyVaultUrl: jwtSecretUri
          identity: identity.id
        }
      ]
    }
    template: {
      containers: [
        {
          name: 'api'
          image: containerImage
          resources: {
            cpu: json('0.25')
            memory: '0.5Gi'
          }
          env: concat(entraIdEnv, [
            {
              name: 'ASPNETCORE_ENVIRONMENT'
              value: 'Production'
            }
            {
              // O Container Apps termina o HTTPS e repassa a requisição por
              // HTTP, com o IP do cliente em X-Forwarded-For. Isto liga o
              // UseForwardedHeaders: sem ele, o rate limit por IP colocaria
              // todos os clientes no mesmo balde (o IP do proxy).
              name: 'ASPNETCORE_FORWARDEDHEADERS_ENABLED'
              value: 'true'
            }
            {
              name: 'ConnectionStrings__Database'
              value: databaseConnectionString
            }
            {
              name: 'Jwt__SigningKey'
              secretRef: 'jwt-signing-key'
            }
            {
              // Liga o AddObservability da API (OpenTelemetry → App Insights).
              name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
              value: appInsights.properties.ConnectionString
            }
            {
              // Liga o App Configuration na API (configuração e flags).
              name: 'AppConfiguration__Endpoint'
              value: appConfig.properties.endpoint
            }
            {
              // Qual identidade o DefaultAzureCredential usa: a app tem só
              // uma user-assigned, mas sem isto ele não sabe qual pedir.
              name: 'AZURE_CLIENT_ID'
              value: identity.properties.clientId
            }
          ])
        }
      ]
      // Até zero réplicas sem tráfego (sem custo e o banco pode pausar);
      // uma só, porque é um ambiente de estudo.
      scale: {
        minReplicas: 0
        maxReplicas: 1
      }
    }
  }
  dependsOn: [
    identityReadsSecrets
    identityPullsImages
    identityReadsConfiguration
  ]
}

// ----------------------------------------------------------------------------
// Saídas (usadas pelos próximos passos do README)
// ----------------------------------------------------------------------------

output registryName string = registry.name
output registryLoginServer string = registry.properties.loginServer
output identityName string = identity.name
output sqlServerFqdn string = sqlServer.properties.fullyQualifiedDomainName
output sqlDatabaseName string = sqlDatabase.name
output keyVaultName string = keyVault.name
output appInsightsName string = appInsights.name
output appConfigName string = appConfig.name
output containerAppName string = containerAppName
output containerAppUrl string = deployApp
  ? 'https://${containerApp!.properties.configuration.ingress.fqdn}'
  : ''
