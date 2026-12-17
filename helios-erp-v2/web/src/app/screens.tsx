import type { ComponentType } from 'react'
import { FilterTermsPage } from '../features/address/filterterms/FilterTermsPage'
import { SalutationsPage } from '../features/address/salutations/SalutationsPage'
import { ResourceFunctionsPage } from '../features/employee/functions/ResourceFunctionsPage'
import { BanksPage } from '../features/finance/banks/BanksPage'
import { CurrencyPage } from '../features/finance/currencies/CurrencyPage'
import { VatPage } from '../features/finance/vat/VatPage'
import { ItemCategoriesPage } from '../features/item/categories/ItemCategoriesPage'
import { ItemGroupsPage } from '../features/item/groups/ItemGroupsPage'
import { CompanyPage } from '../features/systemadmin/companies/CompanyPage'
import { DepartmentsPage } from '../features/systemadmin/departments/DepartmentsPage'
import { NoticesPage } from '../features/systemadmin/notices/NoticesPage'
import { ReplacementsPage } from '../features/systemadmin/replacements/ReplacementsPage'
import { TypesPage } from '../features/systemadmin/types/TypesPage'
import { AccessPage } from '../features/systemadmin/access/AccessPage'
import { MembershipsPage } from '../features/systemadmin/memberships/MembershipsPage'
import { RolesPage } from '../features/systemadmin/roles/RolesPage'
import { UsersPage } from '../features/systemadmin/users/UsersPage'
import { SignInDevicesPage } from '../features/systemadmin/devices/SignInDevicesPage'
import { CustomerGroupsPage } from '../features/customer/groups/CustomerGroupsPage'
import { LedgerAccountsPage } from '../features/finance/ledgeraccounts/LedgerAccountsPage'
import { ApprovalLimitsPage } from '../features/systemadmin/approvallimits/ApprovalLimitsPage'
import { ContractsPage } from '../features/quotation/contracts/ContractsPage'
import { TextBlocksPage } from '../features/document/textblocks/TextBlocksPage'
import { MailTextsPage } from '../features/quotation/mailtexts/MailTextsPage'
import { AgenciesPage } from '../features/employee/agencies/AgenciesPage'
import { TextDocumentsPage } from '../features/document/textdocuments/TextDocumentsPage'
import { CalculationTemplatesPage } from '../features/quotation/calculationtemplates/CalculationTemplatesPage'
import { ProjectChecklistsPage } from '../features/project/checklists/ProjectChecklistsPage'
import { TemplatesPage } from '../features/document/templates/TemplatesPage'
import { ItemsPage } from '../features/item/items/ItemsPage'
import { VehiclesPage } from '../features/employee/vehicles/VehiclesPage'
import { AddressesPage } from '../features/address/addresses/AddressesPage'
import { AgencyEmployeesPage } from '../features/employee/agencyemployees/AgencyEmployeesPage'
import { AgencyVehiclesPage } from '../features/employee/agencyvehicles/AgencyVehiclesPage'
import { EmployeesPage } from '../features/employee/employees/EmployeesPage'
import { CustomersPage } from '../features/customer/customers/CustomersPage'
import { ItemPricesPage } from '../features/item/prices/ItemPricesPage'
import { DossiersPage } from '../features/project/dossiers/DossiersPage'
import { PrintLayoutsPage } from '../features/document/printlayouts/PrintLayoutsPage'
import { OffersPage } from '../features/quotation/offers/OffersPage'
import { OrderPage } from '../features/order/orders/OrderPage'
import { SchedulingBoardPage } from '../features/disposition/board/SchedulingBoardPage'
import { PlanningPage } from '../features/disposition/planning/PlanningPage'
import { AgencyOrdersPage } from '../features/disposition/agencyorders/AgencyOrdersPage'
import { PostOrderDetailPage } from '../features/order/feedback/PostOrderDetailPage'
import { InvoicePage } from '../features/invoice/invoices/InvoicePage'
import { InvoiceSeriesPage } from '../features/invoice/series/InvoiceSeriesPage'
import { TabletExportScreen } from '../features/tablet/TabletExportScreen'
import { WarehousePage } from '../features/warehouse/structure/WarehousePage'
import { RentAccountPage } from '../features/warehouse/rentaccounts/RentAccountPage'
import { RentTransferPage } from '../features/warehouse/renttransfer/RentTransferPage'
import { WarehouseInventoryPage } from '../features/warehouse/inventory/WarehouseInventoryPage'
import { CustomerWarehousePage } from '../features/warehouse/customer-storage/storage/CustomerWarehousePage'
import { CustomerGoodsPage } from '../features/warehouse/customer-storage/goods/CustomerGoodsPage'
import { GoodsCorrectionPage } from '../features/warehouse/customer-storage/corrections/GoodsCorrectionPage'
import { MaterialSlipMaintainPage } from '../features/order/papers/MaterialSlipMaintainPage'
import { DeliveryNotePrintPage } from '../features/order/papers/DeliveryNotePrintPage'
import { EmptyMaterialSlipPage } from '../features/order/papers/EmptyMaterialSlipPage'
import { OrderSlipPrintPage } from '../features/order/papers/OrderSlipPrintPage'
import { WmsClientPage } from '../features/warehouse/wms/clients/WmsClientPage'
import { WmsItemPage } from '../features/warehouse/wms/items/WmsItemPage'
import { WmsItemGroupPage } from '../features/warehouse/wms/catalog/WmsItemGroupPage'
import { WmsItemCategoryPage } from '../features/warehouse/wms/catalog/WmsItemCategoryPage'
import { ItemPriceModelPage } from '../features/warehouse/wms/pricing/ItemPriceModelPage'
import { OrderAddPage } from '../features/warehouse/wms/orders/OrderAddPage'
import { WmsReportsPage } from '../features/warehouse/wms/reports/WmsReportsPage'
import { ScannerSetupPage } from '../features/warehouse/wms/scanner/admin/ScannerSetupPage'
import type { ScreenProps } from './screenProps'

// Verzeichnis der Masken, die bereits gebaut sind: Schlüssel der Maske (`screenKey` aus dem
// Menü der API, im Original der Name des Contexts) → Komponente. Menüeinträge, deren Maske
// hier fehlt, zeigt der Rahmen gesperrt mit dem Hinweis «folgt».

export interface ScreenDefinition {
  component: ComponentType<ScreenProps>
}

const screens = new Map<string, ScreenDefinition>([
  ['Currency', { component: CurrencyPage }],
  ['VAT', { component: VatPage }],
  ['Bank', { component: BanksPage }],
  ['ItemCategory', { component: ItemCategoriesPage }],
  ['AddressSalutation', { component: SalutationsPage }],
  ['ItemGroup', { component: ItemGroupsPage }],
  ['ResourceFunction', { component: ResourceFunctionsPage }],
  ['TextFilter', { component: FilterTermsPage }],
  ['CustomerGroup', { component: CustomerGroupsPage }],
  ['LedgerAccount', { component: LedgerAccountsPage }],
  ['UserAuditRole', { component: ApprovalLimitsPage }],
  ['Contract', { component: ContractsPage }],
  ['TextBlock', { component: TextBlocksPage }],
  ['MailText', { component: MailTextsPage }],
  ['TmpResourceGroup', { component: AgenciesPage }],
  ['TextDocument', { component: TextDocumentsPage }],
  ['CalculationTemplate', { component: CalculationTemplatesPage }],
  ['ProjectChecklist', { component: ProjectChecklistsPage }],
  ['Project', { component: DossiersPage }],
  ['Template', { component: TemplatesPage }],
  ['PrintLayout', { component: PrintLayoutsPage }],
  ['Quotation', { component: OffersPage }],
  ['Order', { component: OrderPage }],
  ['Scheduling', { component: SchedulingBoardPage }],
  ['Planning', { component: PlanningPage }],
  ['TmpResourceGroupSendOrder', { component: AgencyOrdersPage }],
  ['PostOrderDetail', { component: PostOrderDetailPage }],
  ['Invoice', { component: InvoicePage }],
  ['InvoiceSeries', { component: InvoiceSeriesPage }],
  ['ExportMaster', { component: TabletExportScreen }],
  ['Item', { component: ItemsPage }],
  ['Vehicle', { component: VehiclesPage }],
  ['Address', { component: AddressesPage }],
  ['TmpEmployee', { component: AgencyEmployeesPage }],
  ['TmpVehicle', { component: AgencyVehiclesPage }],
  ['Employee', { component: EmployeesPage }],
  ['Customer', { component: CustomersPage }],
  ['ItemPrice', { component: ItemPricesPage }],
  ['Company', { component: CompanyPage }],
  ['CompanyDepartment', { component: DepartmentsPage }],
  ['TypeMaster', { component: TypesPage }],
  ['TextDashboard', { component: NoticesPage }],
  ['UserReplacement', { component: ReplacementsPage }],
  ['User', { component: UsersPage }],
  ['SignInDevices', { component: SignInDevicesPage }],
  ['Role', { component: RolesPage }],
  ['UserCompany', { component: MembershipsPage }],
  ['ContextAccess', { component: AccessPage }],
  ['Warehouse', { component: WarehousePage }],
  // WMS-Welle W6: Menüpunkt «WMS» (F-WM-7, C-097); «Zugriffsberechtigung Web» folgt mit WP5 (W7).
  ['WmsClient', { component: WmsClientPage }],
  ['WmsItem', { component: WmsItemPage }],
  ['WmsItemGroup', { component: WmsItemGroupPage }],
  ['WmsItemCategory', { component: WmsItemCategoryPage }],
  ['ItemPriceModel', { component: ItemPriceModelPage }],
  ['OrderAdd', { component: OrderAddPage }],
  ['WmsReports', { component: WmsReportsPage }],
  ['WmsScannerSetup', { component: ScannerSetupPage }],
  ['RentAccount', { component: RentAccountPage }],
  ['ProjectTransferRentItem', { component: RentTransferPage }],
  ['WarehouseInventory', { component: WarehouseInventoryPage }],
  ['CustomerWarehouse', { component: CustomerWarehousePage }],
  ['CustomerGoods', { component: CustomerGoodsPage }],
  ['CustomerGoodsCorrBooking', { component: GoodsCorrectionPage }],
  ['DeliveryNoteMaintain', { component: MaterialSlipMaintainPage }],
  ['PrintNoteOfMaterial', { component: DeliveryNotePrintPage }],
  ['PrintEmptyNoteOfMaterial', { component: EmptyMaterialSlipPage }],
  ['PrintOrderPapers', { component: OrderSlipPrintPage }],
])

/** Ob die Maske mit diesem Schlüssel bereits gebaut ist. */
export function isScreenAvailable(key: string | null | undefined): key is string {
  return typeof key === 'string' && screens.has(key)
}

export function getScreen(key: string): ScreenDefinition | undefined {
  return screens.get(key)
}
