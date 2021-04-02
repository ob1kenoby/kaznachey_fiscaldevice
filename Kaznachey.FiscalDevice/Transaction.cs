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
        private bool _isTransactionOpen = false;
        private string transactionID;
        private List<Item> items = new List<Item>();
        private string tickedID = null;

        public Transaction(KaznacheyDevice _kaznacheyDevice, FiscalPrinter _fiscalPrinter, string transactionID)
        {
            this.kaznacheyDevice = _kaznacheyDevice;
            this.fiscalPrinter = _fiscalPrinter;
            this.transactionID = transactionID;
        }

        public bool IsOpen()
        {
            return _isTransactionOpen;
        }

        protected void AddItem(Item item)
        {
            if (item is ParkingItem parkingItem)
            {
                tickedID = parkingItem.TicketId;
            }
        }

        protected void PrintReceipt()
        {
            // Open new fiscal receipt
            int attemptCount = 0;
            while (!_isTransactionOpen && attemptCount < 3)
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
                        _isTransactionOpen = true;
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
                kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"New receipt open: {_isTransactionOpen}");
                if (_isTransactionOpen)
                {
                    // Add Items to the receipt
                    bool ticketNumberPrinted = false;
                    attemptCount = 0;
                    while (!ticketNumberPrinted && attemptCount < 3)
                    {
                        if (tickedID != null)
                        {
                            attemptCount++;
                            fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TEXT, $"Номер билета: {tickedID}");
                            ticketNumberPrinted = fiscalPrinter.ResultToBool(fiscalPrinter.printText());
                            if (ticketNumberPrinted)
                                kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Ticket ID {tickedID} is printed: {ticketNumberPrinted}");
                        }
                    }
                    foreach (var item in items)
                    {
                        bool positionAdded = false;
                        if (!item.ItemType.Equals(ItemType.RedeemOfCredit))
                        {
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
                            attemptCount = 0;
                            while (!positionAdded && attemptCount < 3)
                            {
                                attemptCount++;
                                positionAdded = fiscalPrinter.ResultToBool(fiscalPrinter.registration());
                                kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, item added: {positionAdded}");
                            }
                            if (!positionAdded)
                            {
                                kaznacheyDevice.CheckForError();
                            }
                        }
                        else
                        {
                            kaznacheyDevice.WriteTrace(TraceLevel.Error, $"There is no Open Transaction: {fiscalPrinter.errorDescription()}");
                        }
                    }
                }
                else
                {
                    kaznacheyDevice.CheckForError();
                }
            }
        }

        public void Close()
        {
            _isTransactionOpen = false;
        }
    }
}
