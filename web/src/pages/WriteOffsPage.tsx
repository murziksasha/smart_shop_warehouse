import { DocumentType } from '../api/client'
import { DocumentWizard } from '../components/DocumentWizard'

export function WriteOffsPage() {
  return (
    <DocumentWizard
      title="Списання"
      subtitle="Списання товару зі складу (псування, витрата…)"
      documentType={DocumentType.WriteOff}
      showPartner={false}
      showPrices="purchase"
      priceLabel="Собівартість / ціна"
      submitLabel="Провести списання"
    />
  )
}
