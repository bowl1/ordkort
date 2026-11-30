using './main.bicep'

// 可以提交非敏感参数；密码只在执行命令时从终端环境读取。
param namePrefix = 'ordkort'
param appServiceSku = 'B1'
param postgresSku = 'Standard_B1ms'
param postgresPassword = readEnvironmentVariable('ORDKORT_DB_PASSWORD')
