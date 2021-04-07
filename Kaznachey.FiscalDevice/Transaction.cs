using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading.Tasks;
using SkiData.FiscalDevices;
using Atol.Drivers10.Fptr;

namespace Kaznachey.FiscalDevice
{
    class Transaction
    {
        public string TransactionID
        {
            get
            {
                return transactionID;
            }
        }

        private KaznacheyDevice kaznacheyDevice;
        private FiscalPrinter fiscalPrinter;
        private bool isTransactionOpen = true;
        private string transactionID;
        private string ticketID = null;
        private List<Item> items = new List<Item>();
        private List<Payment> payments = new List<Payment>();

        public Transaction(KaznacheyDevice _kaznacheyDevice, FiscalPrinter _fiscalPrinter, string transactionID)
        {
            this.kaznacheyDevice = _kaznacheyDevice;
            this.fiscalPrinter = _fiscalPrinter;
            this.transactionID = transactionID;
        }

        public bool IsOpen()
        {
            return isTransactionOpen;
        }

        public void AddItem(Item item)
        {
            if (item is ParkingItem parkingItem)
            {
                ticketID = parkingItem.TicketId;
            }
            if (!item.ItemType.Equals(ItemType.RedeemOfCredit))
            {
                items.Add(item);
            }
            else
            {
                kaznacheyDevice.WriteTrace(TraceLevel.Warning, "Attempt to add a credit ticket");
            }
        }

        public void AddPayment(Payment payment)
        {
            payments.Add(payment);
        }

        public void PrintReceipt()
        {
            bool receiptOpen = fiscalPrinter.OpenReceipt();
            bool itemsAdded;
            bool paymentsAdded = false;
            bool receiptClosed = false;

            if (receiptOpen)
            {
                fiscalPrinter.PrintTicketNumber(ticketID);
                itemsAdded = fiscalPrinter.AddPositions(items);
                if (itemsAdded)
                    paymentsAdded = fiscalPrinter.AddPayments(payments);
                if (paymentsAdded)
                    receiptClosed = fiscalPrinter.CloseReceipt(this);
                if (!receiptClosed)
                {
                    kaznacheyDevice.WriteTrace(TraceLevel.Error, "Transaction was not closed successfully!");
                    kaznacheyDevice.VoidTransaction();
                }
            }
            else
            {
                kaznacheyDevice.WriteTrace(TraceLevel.Error, $"There is no Open Transaction: {fiscalPrinter.errorDescription()}");
                kaznacheyDevice.CheckError();
            }
            fiscalPrinter.CloseConnection();
        }

        public void Close()
        {
            isTransactionOpen = false;
        }
    }
}
