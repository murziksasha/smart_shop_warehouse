import { DocumentType } from '../api/client'
import { DocumentWizard } from '../components/DocumentWizard'

export function RevaluationPage() {
  return (
    <DocumentWizard
      title="Переоцінка"
      subtitle="Нова роздрібна ціна товару (протокол переоцінки)"
      documentType={DocumentType.Revaluation}
      showPartner={false}
      showPrices="newRetail"
      priceLabel="Нова роздрібна"
      qtyLabel="—"
      submitLabel="Провести переоцінку"
    />
  )
}
