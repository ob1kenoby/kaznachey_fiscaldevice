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
        public bool FiscalDeviceReady
        {
            get { return fiscalDeviceReady; }
        }

        private KaznacheyDevice kaznacheyDevice;
        private Fptr fiscalPrinter;
        private bool fiscalDeviceReady;

        public FiscalPrinter(KaznacheyDevice _kaznacheyDevice, string[] IPSettings)
        {
            this.kaznacheyDevice = _kaznacheyDevice;
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"An instance of the FiscalPrinter class is being instantiated (new fiscal device).");
            this.fiscalPrinter = new Fptr();

            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Setting the model of the fiscal printer.");
            // Sets model of the printer to Kaznachey
            // TO DO: Make config file with the ability to select any ATOL printer
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_MODEL, Constants.LIBFPTR_MODEL_KAZNACHEY_FA.ToString());
            // WriteTrace(TraceLevel.Verbose, $"The model of the fiscal printer is set to {fiscalModel}.");

            // Connection via Ethernet
            // TO DO Get type of connection from FiscalDeviceConfiguration
            string connection = Constants.LIBFPTR_PORT_TCPIP.ToString();
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_PORT, connection);
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Installing Fiscal Device via {connection}.");

            // Sets IP address and port of fiscal device
            // If adding serial connection - move to separate method
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_IPADDRESS, IPSettings[0]);
            fiscalPrinter.setSingleSetting(Constants.LIBFPTR_SETTING_IPPORT, IPSettings[1]);
            fiscalPrinter.applySingleSettings();
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Connection Settings: {fiscalPrinter.getSingleSetting(Constants.LIBFPTR_SETTING_IPADDRESS)}:" +
                $"{fiscalPrinter.getSingleSetting(Constants.LIBFPTR_SETTING_IPPORT)}");

            // Test the connection
            fiscalDeviceReady = false;
            if (OpenConnection())
            {
                // Set the Cashier.
                // TODO: Get cashiers name from the settings and set the parameter to fiscal device
                // Enable it only if it's a desktop printer
                // FiscalPrinter.setParam(1021, "Иванов Иван");
                // FiscalPrinter.setParam(1203, "123456789047");
                // Do not print receipts when opening the shift.
                // TO DO: Get that from the settings file.
                fiscalPrinter.setParam(Constants.LIBFPTR_PARAM_REPORT_ELECTRONICALLY, true);
                SetCurrentTime();
                fiscalDeviceReady = ResultToBool(fiscalPrinter.beep());
            }
            CloseConnection();
            kaznacheyDevice.WriteTrace(TraceLevel.Verbose, $"Initialisation succesfull: {fiscalDeviceReady}");

            if (!fiscalDeviceReady)
            {
                kaznacheyDevice.CheckError();
            }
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
                kaznacheyDevice.ClearError(fiscalDeviceReady);
                deviceState = new StateInfo(fiscalDeviceReady, sdErrorCode, errorDescription);
            }
            else
            {
                deviceState = kaznacheyDevice.CheckError();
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
