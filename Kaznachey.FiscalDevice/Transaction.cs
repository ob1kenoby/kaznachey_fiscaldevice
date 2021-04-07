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
        private string tickedID = null;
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
                tickedID = parkingItem.TicketId;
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
            bool receiptOpen = OpenReceipt();
            bool itemsAdded;
            bool paymentsAdded = false;
            bool receiptClosed = false;

            if (receiptOpen)
            {
                PrintTicketNumber();
                itemsAdded = AddPositions();
                if (itemsAdded)
                    paymentsAdded = AddPayments();
                if (paymentsAdded)
                    receiptClosed = CloseReceipt();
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

        private bool OpenReceipt()
        {
            bool receiptOpen = false;
            int attemptCount = 0;
            while (!isTransactionOpen && attemptCount < 3)
            {
                attemptCount++;
                kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Open new receipt on a Fiscal Device. Attempt No {attemptCount}");
                if (fiscalPrinter.OpenConnection())
                {
                    // Print the receipt on the receipt printer (not electronic)
                    fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_RECEIPT_ELECTRONICALLY, false);
                    fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_RECEIPT_TYPE, Constants.LIBFPTR_RT_SELL);
                    if (fiscalPrinter.ResultToBool(fiscalPrinter.openReceipt()))
                    {
                        receiptOpen = true;
                    }
                    else
                    {
                        kaznacheyDevice.WriteTrace(TraceLevel.Error, $"Error opening the receipt: {fiscalPrinter.errorDescription()}");
                        if (fiscalPrinter.errorCode() == 68)
                        {
                            kaznacheyDevice.EndOfDay();
                        }
                        else if (fiscalPrinter.errorCode() == 69)
                        {
                            kaznacheyDevice.VoidTransaction();
                        }
                    }
                }
            }
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"New receipt open: {isTransactionOpen}");
            return receiptOpen;
        }

        private bool AddPositions()
        {
            bool positionsAdded = true;
            // Add Items to the receipt
            foreach (var item in items)
            {
                bool positionAdded = false;
                // Name of the position
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_COMMODITY_NAME, item.Name);
                // Set's the price of 1 item
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_PRICE, (double)item.UnitPrice);
                // Set quantity
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_QUANTITY, (double)item.Quantity);
                // Set the VAT to 20%
                // TO DO ? Some way to configure VAT
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TAX_TYPE, Constants.LIBFPTR_TAX_VAT20);
                // Set the type of the commodity to SERVICE
                fiscalPrinter.setParam(1212, 4);
                // register the position
                kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Add new item: {item.ToExtendedString()}");
                int attemptCount = 0;
                while (!positionAdded && attemptCount < 3)
                {
                    attemptCount++;
                    positionAdded = fiscalPrinter.ResultToBool(fiscalPrinter.registration());
                    kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, item added: {positionAdded}");
                }
                if (!positionAdded)
                {
                    kaznacheyDevice.CheckError();
                    positionsAdded = false;
                }
            }
            return positionsAdded;
        }

        private bool AddPayments()
        {
            bool paymentsAdded = true;
            foreach (var payment in payments)
            {
                // Set the payment type to electronic or cash
                kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Payment type is {payment.PaymentType}");
                bool isElectronicPayment = PaymentType.CreditCard.Equals(payment.PaymentType);
                if (isElectronicPayment)
                {
                    fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_PAYMENT_TYPE, Constants.LIBFPTR_PT_ELECTRONICALLY);
                }
                else
                {
                    fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_PAYMENT_TYPE, Constants.LIBFPTR_PT_CASH);
                }
                // Amount of payment
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_PAYMENT_SUM, (double)payment.Amount);
                bool paymentAdded = false;
                int attemptCount = 0;
                while (!paymentAdded && attemptCount < 3)
                {
                    attemptCount++;
                    paymentAdded = fiscalPrinter.ResultToBool(fiscalPrinter.payment());
                    kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, payment added: {paymentAdded}");
                }
                kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Add new payment: {payment.ToExtendedString()}");
                if (!paymentAdded)
                {
                    kaznacheyDevice.CheckError();
                    paymentsAdded = false;
                }
                if (isElectronicPayment)
                {
                    PrintElectronicReceipt(payment.Description);
                }
            }
            return paymentsAdded;
        }

        private bool CloseReceipt()
        {
            bool transactionClosed = false;
            int attemptCount = 0;
            while (!transactionClosed && attemptCount < 3)
            {
                attemptCount++;
                transactionClosed = fiscalPrinter.ResultToBool(fiscalPrinter.closeReceipt());
                kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, transaction closed: {transactionClosed}");
            }
            if (transactionClosed && !fiscalPrinter.ResultToBool(fiscalPrinter.checkDocumentClosed()))
            {
                Close();
            }
            else
            {
                kaznacheyDevice.WriteTrace(TraceLevel.Error, "Unable to close the receipt");
                kaznacheyDevice.CheckError();
            }
            this.isTransactionOpen = !transactionClosed;
            return transactionClosed;
        }

        private void PrintTicketNumber()
        {
            if (tickedID != null)
            {
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TEXT, $"Номер билета: {tickedID}");
                bool ticketNumberPrinted = fiscalPrinter.ResultToBool(fiscalPrinter.printText());
                if (ticketNumberPrinted)
                    kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Ticket ID {tickedID} is printed: {ticketNumberPrinted}");
            }
        }

        private void PrintElectronicReceipt(string electronicReceipt)
        {
            fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TEXT_WRAP, 1);
            foreach (string line in electronicReceipt.Split((char)0x7f))
            {
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TEXT, line);
                fiscalPrinter.printText();
            }
        }

        public void Close()
        {
            isTransactionOpen = false;
        }
    }
}
