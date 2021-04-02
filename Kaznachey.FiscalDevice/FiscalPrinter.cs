using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Atol.Drivers10.Fptr;
using SkiData.FiscalDevices;
using System.Diagnostics;

namespace Kaznachey.FiscalDevice
{
    class FiscalPrinter : Fptr
    {
        private KaznacheyDevice kaznacheyDevice;
        private Fptr fiscalPrinter;
        private bool hasError;

        public FiscalPrinter(KaznacheyDevice _kaznacheyDevice)
        {
            this.kaznacheyDevice = _kaznacheyDevice;
            this.fiscalPrinter = new Fptr();
        }

        public bool ResultToBool(int result)
        {
            return result >= 0;
        }


        public void SetCurrentTime()
        {
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Setting date and time: {DateTime.Now}");
            fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_DATE_TIME, DateTime.Now);
        }

        public StateInfo CheckState()
        {
            StateInfo deviceState;
            bool fiscalDeviceReady = false;
            //bool isPaperNearEnd;
            SkiDataErrorCode sdErrorCode = SkiDataErrorCode.Ok;
            string errorDescription = "Todo bien";
            if (OpenConnection())
            {
                fiscalDeviceReady = ResultToBool(fiscalPrinter.beep());
                if (fiscalPrinter.getParamBool(Constants.LIBFPTR_PARAM_PAPER_NEAR_END))
                {
                    // TO DO ЗАКАНЧИВАТЕСЯ БУМАГА
                    //this.IrregularityDetected?.Invoke(this, new IrregularityDetectedEventArgs("Заканчивается бумага", SkiDataIrregularityCode.FiscalDeviceWarning));
                }
                CloseConnection();
            }
            if (fiscalDeviceReady)
            {
                if (hasError) // || hasWarning)
                {
                    kaznacheyDevice.ClearError(fiscalDeviceReady);
                }
                deviceState = new StateInfo(fiscalDeviceReady, sdErrorCode, errorDescription);
            }
            else
            {
                deviceState = kaznacheyDevice.CheckForError();
            }
            return deviceState;
        }

        public bool OpenConnection()
        {
            if (!fiscalPrinter.isOpened())
            {
                fiscalPrinter.open();
            }
            bool isOpened = fiscalPrinter.isOpened();
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Connection to the fiscal device is open: {isOpened}");
            return isOpened;
        }

        public void CloseConnection()
        {
            if (fiscalPrinter.isOpened())
            {
                fiscalPrinter.close();
            }
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Connection to the fiscal device is closed: {!fiscalPrinter.isOpened()}");
        }
    }
}
