using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SkiData.FiscalDevices;
using Atol.Drivers10.Fptr;

namespace Kaznachey.FiscalDevice
{
    class Transaction
    {
        protected string TransactionID
        {
            get
            {
                return _transactionID;
            }
        }

        private bool _isTransactionOpen = false;
        private string _transactionID;
        private List<Item> items = {};
        private string _tickedID = null;

        protected Transaction(string transactionID)
        {
            this._transactionID = transactionID;
        }

        protected bool IsOpen()
        {
            return _isTransactionOpen;
        }

        protected void AddItem(Item item)
        {
            if (item is ParkingItem parkingItem)
            {
                _tickedID = parkingItem.TicketId;
            }
        }

        protected void PrintReceipt()
        {
            // Open new fiscal receipt
            int attemptCount = 0;
            while (!_isTransactionOpen && attemptCount < 3)
            {
                attemptCount++;
                WriteTrace(TraceLevel.Verbose, $"Open new receipt on a Fiscal Device. Attempt No {attemptCount}");
                if (KaznacheyDevice.OpenConnection())
                {
                    // Print the receipt on the receipt printer (not electronic)
                    KaznacheyDevice.FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_RECEIPT_ELECTRONICALLY, false);
                    KaznacheyDevice.FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_RECEIPT_TYPE, Constants.LIBFPTR_RT_SELL);
                    if (OtherMethods.ResultToBool(KaznacheyDevice.FiscalPrinter.openReceipt()))
                    {
                        _isTransactionOpen = true;
                    }
                    else 
                    {
                        WriteTrace(TraceLevel.Error, $"Error opening the receipt: {FiscalPrinter.errorDescription()}");
                        if (FiscalPrinter.errorCode() == 68)
                        {
                            KaznacheyDevice.EndOfDay();
                        }
                        else if (FiscalPrinter.errorCode() == 69)
                        {
                            KaznacheyDevice.VoidTransaction();
                        }
                    }
                }
                WriteTrace(TraceLevel.Verbose, $"New receipt open: {_isTransactionOpen}");
                if (_isTransactionOpen)
                {
                    // Add Items to the receipt
                    bool ticketNumberPrinted = false;
                    attemptCount = 0;
                    while (!ticketNumberPrinted && attemptCount < 3)
                    {
                        if (_tickedID != null)
                        {
                            attemptCount++;
                            KaznacheyDevice.FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TEXT, $"Номер билета: {_ticketID}");
                            ticketNumberPrinted = ResultToBool(FiscalPrinter.printText());
                            if (ticketNumberPrinted)
                                WriteTrace(TraceLevel.Verbose, $"Ticket ID {parkingItem.TicketId} is printed: {ticketNumberPrinted}");
                        }
                    }
                    foreach (var item in items)
                    {
                        bool positionAdded = false;
                        if (!item.ItemType.Equals(ItemType.RedeemOfCredit))
                        {
                            // Name of the position
                            FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_COMMODITY_NAME, item.Name);
                            // Set's the price of 1 item
                            FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_PRICE, (double)item.UnitPrice);
                            // Set quantity
                            FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_QUANTITY, (double)item.Quantity);
                            // Set the VAT to 20%
                            // TO DO ? Some way to configure VAT
                            FiscalPrinter.setParam(Constants.LIBFPTR_PARAM_TAX_TYPE, Constants.LIBFPTR_TAX_VAT20);
                            // Set the type of the commodity to SERVICE
                            FiscalPrinter.setParam(1212, 4);
                            // register the position
                            WriteTrace(TraceLevel.Verbose, $"Add new item: {item.ToExtendedString()}");
                            int attemptCount = 0;
                            while (!positionAdded && attemptCount < 3)
                            {
                                attemptCount++;
                                positionAdded = ResultToBool(FiscalPrinter.registration());
                                WriteTrace(TraceLevel.Verbose, $"Attempt no {attemptCount}, item added: {positionAdded}");
                            }
                            if (!positionAdded)
                            {
                                CheckForError();
                            }
                        }
                        else
                        {
                            WriteTrace(TraceLevel.Error, $"There is no Open Transaction: {FiscalPrinter.errorDescription()}");
                        }
                    }
                }
                else
                {
                    KaznacheyDevice.CheckForError();
                }
            }
        }

        private void Close()
        {
            _isTransactionOpen = false;
        }
    }
}
