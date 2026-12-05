import { DocumentType } from '../api/client'
import { DocumentWizard } from '../components/DocumentWizard'

export function TransfersPage() {
  return (
    <DocumentWizard
      title="Внутрішнє переміщення"
      subtitle="Передача товару між складами · скан · live stock після проведення"
      documentType={DocumentType.Transfer}
      showPartner={false}
      showTargetWarehouse
      showPrices="none"
      qtyLabel="К-сть"
      submitLabel="Провести переміщення"
      testIdPrefix="transfer"
    />
  )
}
