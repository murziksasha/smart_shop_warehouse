import { DocumentType } from '../api/client'
import { DocumentWizard } from '../components/DocumentWizard'

export function ReceiptsPage() {
  return (
    <DocumentWizard
      title="Прихід товару"
      subtitle="Оприбуткування на склад · скан · проведення залишків"
      documentType={DocumentType.Receipt}
      partnerKind={2}
      showPrices="purchase"
      priceLabel="Закуп"
      submitLabel="Провести прихід"
      testIdPrefix="receipt"
    />
  )
}
