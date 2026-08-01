import { DocumentType } from '../api/client'
import { DocumentWizard } from '../components/DocumentWizard'

export function ReceiptsPage() {
  return (
    <DocumentWizard
      title="Прихід товару"
      subtitle="Оприбуткування на склад з проведенням залишків"
      documentType={DocumentType.Receipt}
      partnerKind={2}
      showPrices="purchase"
      priceLabel="Закуп"
      submitLabel="Провести прихід"
    />
  )
}
